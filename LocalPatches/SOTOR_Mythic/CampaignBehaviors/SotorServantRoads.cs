using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Extensions;
using SOTOR.Items;
using SOTOR.Quests;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServantRoads
    {

        public const string KNotes = "srv_notes";
        public const string KTeachJab = "srv_teach_jab";
        public const string KTeachAsked = "srv_teach_asked";
        public const string KTipAsked = "srv_tip_asked";
        public const string KTaught = "srv_taught";
        public const string KCache = "srv_cache";
        public const string KCacheMort = "srv_cache_mort";
        public const string KGem = "srv_gem_1";
        public const string KShopMort = "srv_shop_mort";
        public const string KShopWeek = "srv_shop_week";
        public const string KPurseWeek = "srv_purse_week";
        public const string KHireWeek = "srv_hire_week";
        public const string KHire = "srv_hire:";

        public const int NotesScrolls = 50;
        public const int WarpstonePerTier = 10, LoreWarpstone = 10;
        public const int CachePieces = 2, PieceTraits = 1;
        public const int Purse = 3000;

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static int Get(string key) => B?.Get(key) ?? 0;

        private static void Set(string key, int value) => B?.SetValue(key, value);

        private static bool Lich => B != null && B.Path == SotorPath.Lich;
        private static bool Accepted => Lich && B.Step == SotorPathStep.Accepted;
        public static bool Risen => Lich && B.Step == SotorPathStep.Risen;
        private static bool AtStage(int stage) => Accepted && B.Stage == stage;

        private static int WeekNow => (int)CampaignTime.Now.ToWeeks;

        private static Settlement Sanctum => string.IsNullOrEmpty(B?.SanctumId) ? null : Settlement.Find(B.SanctumId);

        private static SotorMythicQuest Quest => SotorMythicQuest.Active(SotorPath.Lich);

        public static int Notes => Get(KNotes);

        public static bool NotesOfferDue => AtStage(SotorMythicPathBehavior.LichTomes) && Get(SotorServant.KMeeting) > 0
                                            && Notes == 0 && SotorRestlessCryptBehavior.CanMakeBarrows && PlannedSpot() != null;

        public static bool NotesOpen => AtStage(SotorMythicPathBehavior.LichTomes) && Notes == 1 && SotorRestlessCryptBehavior.CanMakeBarrows
                                        && PlannedSpot() != null;

        public static bool NotesWon => Notes == 3;

        public static bool NotesLateDue => Notes == 3 && Lich && (Risen || (Accepted && B.Stage > SotorMythicPathBehavior.LichTomes));

        public static Settlement NotesBarrow
        {
            get
            {
                string id = SotorServantRoadsBehavior.Current?.NotesBarrowId;
                return string.IsNullOrEmpty(id) ? null : Settlement.Find(id);
            }
        }

        public static bool IsNotesBarrow(Settlement s) => s != null && (Notes == 1 || Notes == 2) && NotesBarrow == s && SotorRestlessCryptBehavior.IsCrypt(s);

        private static bool Made(Settlement s) => s != null && SotorRestlessCryptBehavior.IsCrypt(s)
                                                  && s.StringId == SotorServantRoadsBehavior.Current?.NotesBarrowId;

        private static void Mark(Settlement s)
        {
            if (s == null) return;
            SotorGameCompat.SpotHideout(s);
            s.IsVisible = true;
            Quest?.Track(s);
        }

        private static readonly HashSet<string> _refused = new HashSet<string>();

        private const int NotesPick = 5;

        private static Settlement PlannedSpot()
        {
            var me = SotorServantRoadsBehavior.Current;
            if (me == null) return null;
            Settlement planned = string.IsNullOrEmpty(me.NotesBarrowId) ? null : Settlement.Find(me.NotesBarrowId);
            if (Free(planned) || Made(planned)) return planned;
            MobileParty main = MobileParty.MainParty;
            if (main == null) return null;
            var close = Hideout.All.Select(h => h?.Settlement).Where(Free)
                .OrderBy(s => s.Position.Distance(main.Position)).Take(NotesPick).ToList();
            Settlement pick = close.Count == 0 ? null : close[MBRandom.RandomInt(close.Count)];
            me.NotesBarrowId = pick?.StringId ?? "";
            if (pick != null) SotorLog.Info($"Servant roads: his notes' barrow planned in {pick.StringId}, one of the {close.Count} free hideouts nearest you, at random.");
            return pick;
        }

        private static bool Free(Settlement s) => s != null && s.IsHideout && !_refused.Contains(s.StringId)
                                                  && SotorRestlessCryptBehavior.CanClaim(s) && SotorLichBarrowTips.Reachable(s);

        private static Settlement NearestTown(Settlement s)
        {
            if (s == null) return null;
            try { return SettlementHelper.FindNearestSettlementToSettlement(s, MobileParty.NavigationType.Default, x => x.IsTown || x.IsCastle) ?? s; }
            catch { return s; }
        }

        public static bool SetNotesPlace()
        {
            Settlement at = Notes == 2 ? NotesBarrow : PlannedSpot();
            if (at == null) return false;
            MBTextManager.SetTextVariable("SETTLEMENT", NearestTown(at)?.Name ?? at.Name);
            return true;
        }

        public static void ShowNotesBarrow()
        {
            try
            {
                if (Notes == 0) Set(KNotes, 1);
                Settlement made = MakeNotesBarrow(out string report);
                if (made == null)
                {
                    SotorLog.Warn($"Servant roads: he named his notes' barrow but it could not be made ({report}).");
                    return;
                }
                Mark(made);
                SotorLog.Info($"Servant roads: he named his notes' barrow, {made.Name} ({made.StringId}); marked. {report}");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: marking his notes' barrow failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static Settlement MakeNotesBarrow(out string report)
        {
            report = "";
            var me = SotorServantRoadsBehavior.Current;
            var crypts = SotorRestlessCryptBehavior.Current;
            if (me == null || crypts == null)
            {
                report = "no roads or barrows logic";
                return null;
            }
            Settlement had = NotesBarrow;
            if (Made(had)) return had;
            Settlement made = null;
            report = "no free hideout";

            for (int tries = 0; tries < 4 && made == null; tries++)
            {
                Settlement spot = PlannedSpot();
                if (spot == null) break;
                report = crypts.MakeCryptNearPlayer(spot.StringId, true);
                if (SotorRestlessCryptBehavior.IsCrypt(spot)) made = spot;
                else
                {
                    _refused.Add(spot.StringId);
                    me.NotesBarrowId = "";
                }
            }

            if (made != null) me.NotesBarrowId = made.StringId;
            return made;
        }

        public static void TakeNotes()
        {
            try
            {
                Settlement made = MakeNotesBarrow(out string report);
                if (made == null)
                {
                    SotorLog.Warn($"Servant roads: his notes' barrow could not be made ({report}); the offer stays open.");
                    return;
                }
                Set(KNotes, 2);
                Mark(made);
                var line = SotorText.GetObject("sotor_servant_log_notes");
                line.SetTextVariable("SETTLEMENT", NearestTown(made)?.Name ?? made.Name);
                Quest?.Journal(line);
                SotorLog.Info($"Servant roads: his notes are in the barrow {made.Name} ({made.StringId}); marked. {report}");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: taking his notes failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void OnPlayerBattleEnded(MapEvent mapEvent)
        {
            try
            {

                if (mapEvent == null || (Notes != 1 && Notes != 2)) return;
                Settlement s = mapEvent.MapEventSettlement;
                string id = SotorServantRoadsBehavior.Current?.NotesBarrowId;
                if (s == null || string.IsNullOrEmpty(id) || s.StringId != id || !SotorRestlessCryptBehavior.IsCrypt(s)) return;
                if (!mapEvent.HasWinner || mapEvent.PlayerSide != mapEvent.WinningSide) return;
                ItemObject scroll = MBObjectManager.Instance.GetObject<ItemObject>(SotorPhylactery.ArcaneScrollId);
                var roster = PlayerEncounter.Current?.RosterToReceiveLootItems ?? PartyBase.MainParty?.ItemRoster;
                if (scroll == null || roster == null) return;
                roster.AddToCounts(scroll, NotesScrolls);
                Set(KNotes, 3);
                Quest?.Untrack(s);
                B?.RefreshQuest();
                SotorLog.Info($"Servant roads: his notes ({NotesScrolls} Arcane Scrolls) taken from {s.StringId}; Mort's sign-off takes them "
                              + "(a word on them if the servant is near), or past it his late line.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: his notes' fight end failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void NotesSaid(string how)
        {
            Set(KNotes, 4);
            SotorLog.Info($"Servant roads: his notes are done with ({how}).");
        }

        internal static void CheckNotesBarrow(string when)
        {
            int n = Notes;
            if (n != 1 && n != 2) return;
            Settlement s = NotesBarrow;
            if (Made(s))
            {
                Mark(s);
                return;
            }
            if (s != null) Quest?.Untrack(s);
            if (n != 2) return;
            Set(KNotes, 1);
            SotorLog.Info($"Servant roads: his notes' barrow is gone ({when}) without your raid; the offer is open again.");
        }

        public static bool TeachOffered => Risen || (Accepted && B.Stage >= SotorMythicPathBehavior.LichTomes);

        public const int TeachSlots = 8;

        public sealed class TeachRow
        {
            public string Id;
            public bool IsLore;
            public int Cost;
            public TextObject Name;
        }

        public enum TeachOutcome { None, Taught, Short }

        internal static TeachOutcome LastTeach;
        internal static string LastTeachLine;
        internal static int LastTeachCost;

        public static List<TeachRow> TeachRows()
        {
            var rows = new List<TeachRow>();
            Hero main = Hero.MainHero;
            var info = main?.GetExtendedInfo();
            if (info == null) return rows;
            try
            {
                if (!info.HasLore(SotorLores.LoreOfNecromancy))
                {
                    rows.Add(new TeachRow
                    {
                        Id = SotorLores.LoreOfNecromancy, IsLore = true, Cost = LoreWarpstone,
                        Name = new TextObject("{=!}" + SotorLores.TitleFor(SotorLores.LoreOfNecromancy)),
                    });
                    return rows;
                }
                foreach (var t in AbilityFactory.GetTemplatesByLore(SotorLores.LoreOfNecromancy)
                             .Where(t => t?.StringID != null && !info.HasSpell(t.StringID) && !main.HasAbility(t.StringID))
                             .OrderBy(t => t.SpellTier).ThenBy(t => t.StringID, StringComparer.Ordinal).Take(TeachSlots))
                    rows.Add(new TeachRow { Id = t.StringID, Cost = CostOf(t), Name = SpellName(t) });
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: his lessons could not be listed ({ex.GetType().Name}): {ex.Message}");
            }
            return rows;
        }

        public static bool AnyToTeach => TeachRows().Count > 0;

        public static TeachRow NextRow() => TeachRows().FirstOrDefault();

        public static int CostOf(AbilityTemplate t) => WarpstonePerTier * Math.Max(1, t?.SpellTier ?? 1);

        private static TextObject SpellName(AbilityTemplate t) => new TextObject("{=!}" + (string.IsNullOrEmpty(t?.Name) ? t?.StringID : t.Name));

        public static bool SetTeachRow(int i)
        {
            var rows = TeachRows();
            if (i < 0 || i >= rows.Count) return false;
            var label = SotorText.GetObject("sotor_servant_p_teach_spell");
            label.SetTextVariable("SPELL", rows[i].Name);
            label.SetTextVariable("COST", rows[i].Cost);
            MBTextManager.SetTextVariable("SOTOR_SRV_TEACH_" + i, label, false);
            return true;
        }

        public static void PickTeachRow(int i)
        {
            LastTeach = TeachOutcome.None;
            LastTeachLine = null;
            try
            {
                var rows = TeachRows();
                if (i < 0 || i >= rows.Count) return;
                TeachRow row = rows[i];
                Hero main = Hero.MainHero;
                var info = main?.GetExtendedInfo();
                if (info == null) return;
                int have = SotorPhylactery.CountInPacks(SotorPhylactery.WarpstoneDustId);
                if (have < row.Cost)
                {
                    LastTeach = TeachOutcome.Short;
                    LastTeachCost = row.Cost;
                    SotorLog.Info($"Servant roads: his {row.Id} lesson wants {row.Cost} Warpstone, {have} carried; no credit.");
                    return;
                }
                int taken = SotorPhylactery.TakeFromPacks(SotorPhylactery.WarpstoneDustId, row.Cost);
                main.AddAttribute("AbilityUser");
                main.AddAttribute("SpellCaster");
                if (row.IsLore)
                {
                    info.AddLore(row.Id);
                    SOTOR.AbilitySystem.SotorLearnedBanner.Lore(row.Id);
                    LastTeachLine = "sotor_servant_teach_spell_SummonSkeleton";
                }
                else
                {
                    if (!info.HasSpell(row.Id))
                    {
                        info.AddSpell(row.Id);
                        SOTOR.AbilitySystem.SotorLearnedBanner.Spell(row.Id);
                    }
                    if (!main.HasAbility(row.Id)) main.AddAbility(row.Id);
                    string line = "sotor_servant_teach_spell_" + row.Id;
                    LastTeachLine = string.IsNullOrEmpty(SotorText.GetObject(line, "").Value) ? "sotor_servant_teach_spell_SummonSkeleton" : line;
                }
                Set(KTaught, Get(KTaught) + 1);
                LastTeach = TeachOutcome.Taught;
                B?.RefreshQuest();
                SotorLog.Info($"Servant roads: he taught {(row.IsLore ? "the lore " : "")}{row.Id} for {taken} Warpstone; {Get(KTaught)} taught.");
            }
            catch (Exception ex)
            {
                LastTeach = TeachOutcome.None;
                SotorLog.Warn($"Servant roads: his lesson failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static bool SetTeachAnswer(TeachOutcome want)
        {
            if (LastTeach != want) return false;
            if (want == TeachOutcome.Taught && !string.IsNullOrEmpty(LastTeachLine))
            {
                MBTextManager.SetTextVariable("SOTOR_SRV_LINE", SotorText.GetObject(LastTeachLine));
                return true;
            }
            if (want == TeachOutcome.Short)
            {
                var line = SotorText.GetObject("sotor_servant_teach_short");
                line.SetTextVariable("COST", LastTeachCost);
                MBTextManager.SetTextVariable("SOTOR_SRV_LINE", line);
                return true;
            }
            return false;
        }

        public static int Cache => Get(KCache);

        public static bool CacheOfferDue => CacheStage && Cache == 0;

        public static bool CacheOpen => CacheStage && Cache == 1;

        private static bool CacheStage => AtStage(SotorMythicPathBehavior.LichPhylactery) && B.PhylStep >= SotorMythicPathBehavior.PhylGather;

        public static bool CacheTaken => Cache == 2;

        public static void CacheOffered()
        {
            if (Cache == 0) Set(KCache, 1);
        }

        public static void CacheYes()
        {
            var b = B;
            if (b == null || Cache >= 2) return;
            var roster = MobileParty.MainParty?.ItemRoster;
            Hero him = SotorServant.Find();
            var names = new List<string>();
            for (int i = 0; i < CachePieces && roster != null; i++)
            {
                ItemObject piece = null;

                try { piece = SOTOR.CampaignBehaviors.SotorBarrowHoardBehavior.MintRandomPiece(PieceTraits); }
                catch (Exception ex) { SotorLog.Warn($"Servant roads: his piece could not be made ({ex.GetType().Name}): {ex.Message}"); }
                if (piece == null) continue;
                roster.AddToCounts(piece, 1);
                names.Add(piece.Name.ToString());
                try
                {
                    TextObject text = SotorText.GetObject("sotor_servant_cache_received");
                    text.SetTextVariable("COUNT", 1);
                    text.SetTextVariable("ITEM", piece.Name);
                    if (him?.CharacterObject != null) StringHelpers.SetCharacterProperties("HERO", him.CharacterObject, text);

                    InformationManager.DisplayMessage(new InformationMessage(text.ToString(), Colors.Magenta));
                }
                catch (Exception ex) { SotorLog.Warn($"Servant roads: his piece's message failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            if (names.Count == 0)
            {

                int pieces = Math.Max(0, Math.Min(CachePieces, SotorPhylactery.ItemsTarget - SotorPhylactery.ItemsFed(b)));
                b.Add(SotorPhylactery.KItems, pieces);
                SotorLog.Warn($"Servant roads: no piece could be made; {pieces} fed straight into the vessel instead.");
            }
            Set(KCache, 2);
            b.RefreshQuest();
            SotorLog.Info($"Servant roads: he gave you [{string.Join(", ", names)}] for the vessel.");
        }

        public static void CacheNo()
        {
            if (Cache >= 2) return;
            Set(KCache, 3);
            SotorLog.Info("Servant roads: his enchanted pieces refused; they go into his own gem.");
        }

        public static bool CacheMortDue => CacheTaken && Get(KCacheMort) == 0;

        public static void CacheMortSaid() => Set(KCacheMort, 1);

        public static string GemLineDue(out int next)
        {
            int said = Get(KGem);
            next = said + 1;
            if (said == 0)
            {
                if (Cache < 2 || !Accepted || B.Stage < SotorMythicPathBehavior.LichPhylactery) return null;
                return Cache == 2 ? "sotor_servant_gem_1" : "sotor_servant_gem_1b";
            }
            if (said == 1 && Accepted && B.Stage >= SotorMythicPathBehavior.LichSpouse) return "sotor_servant_gem_2";
            if (said <= 2 && Risen && !SotorServantInterlude.Over)
            {
                next = 3;
                return "sotor_servant_gem_3";
            }
            return null;
        }

        public static string GemLineDue() => GemLineDue(out int _);

        public const string KGemMort = "srv_gem_mort";

        public static bool GemMortOpen => Get(KGemMort) == 0;

        public static void GemMortSaid() => Set(KGemMort, 1);

        public static void OpenShopOnTheRoad()
        {
            try
            {
                Settlement s = Sanctum;
                if (s == null || s.SettlementComponent == null || s.ItemRoster == null)
                {
                    SotorLog.Warn("Servant roads: his shelf needs the Sanctum; not opened from the road.");
                    return;
                }
                Restock(s, false);
                TopUpPurse(s.SettlementComponent);
                InventoryScreenHelper.OpenScreenAsTrade(s.ItemRoster, s.SettlementComponent, InventoryScreenHelper.InventoryCategoryType.None,
                    () => SotorBloodKeep.RefreshPartyAgents());
                SotorLog.Info($"Servant roads: his shelf opened from the road ({s.ItemRoster.Count} kind(s), purse {s.SettlementComponent.Gold}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: his shelf from the road failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static bool TipsOffered => Risen || (Accepted && B.Stage >= SotorMythicPathBehavior.LichPhylactery);

        internal static SotorLichBarrowTips.Answer Tip;
        internal static bool TipHoard;

        public static void AskTip()
        {
            Set(KTipAsked, 1);
            Tip = SotorLichBarrowTips.AskNearest(out Settlement near, out Settlement barrow);
            TipHoard = SotorSettings.EnableEnchanting && SotorSettings.EnableMagicItemLoot;
            try
            {
                MBTextManager.SetTextVariable("SETTLEMENT", near?.Name ?? new TextObject(""));
                int dead = DeadIn(barrow);

                MBTextManager.SetTextVariable("HOARD", SotorText.GetObject(dead >= 75 ? "sotor_servant_hoard_blood" : "sotor_servant_hoard_small"));
                SotorLog.Info($"Servant roads: his barrow tip is {Tip} ({barrow?.StringId ?? "-"}, {dead} dead, hoard {(TipHoard ? "on" : "off")}).");
            }
            catch { }
        }

        private static int DeadIn(Settlement s)
        {
            if (s == null) return 0;
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            int n = 0;
            foreach (MobileParty p in s.Parties)
                if (p?.ActualClan != null && p.ActualClan == clan) n += p.MemberRoster.TotalManCount;
            return n;
        }

        public static bool ShopOpen => Risen && SotorServant.AtHisBroom && SotorServant.Yielded && Sanctum != null;

        private static IEnumerable<string> OwnWork()
        {
            try { return SotorWizardWardrobeBehavior.LoreGear(SotorLores.LoreOfNecromancy) ?? Enumerable.Empty<string>(); }
            catch { return Enumerable.Empty<string>(); }
        }

        private static ItemObject Item(string id) => MBObjectManager.Instance.GetObject<ItemObject>(id);

        public const string KShelf = "srv_shelf:";

        internal static int Restock(Settlement s, bool force)
        {
            ItemRoster shelf = s?.ItemRoster;
            var b = B;
            if (shelf == null || b == null) return 0;
            if (!force && Get(KShopWeek) == WeekNow + 1) return 0;
            foreach (var kv in b.CountersStartingWith(KShelf))
            {
                b.RemoveCounter(kv.Key);
                ItemObject item = Item(kv.Key.Substring(KShelf.Length));
                if (item == null || kv.Value <= 0) continue;
                var plain = new EquipmentElement(item);
                int index = shelf.FindIndexOfElement(plain);
                int left = index < 0 ? 0 : shelf.GetElementNumber(index);
                if (left > 0) shelf.AddToCounts(plain, -Math.Min(left, kv.Value));
            }
            int kinds = 0;
            void Put(ItemObject item, int n)
            {
                if (item == null || n <= 0) return;
                shelf.AddToCounts(item, n);
                b.SetValue(KShelf + item.StringId, b.Get(KShelf + item.StringId) + n);
                kinds++;
            }

            foreach (string id in OwnWork()) Put(Item(id), 1);
            Set(KShopWeek, WeekNow + 1);
            SotorLog.Info($"Servant roads: his shelf restocked for week {WeekNow} ({kinds} kind(s) put on; {shelf.Count} kind(s) on it).");
            return kinds;
        }

        private static void TopUpPurse(SettlementComponent purse)
        {
            if (purse == null || Get(KPurseWeek) == WeekNow + 1) return;
            Set(KPurseWeek, WeekNow + 1);
            if (purse.Gold < Purse) purse.ChangeGold(Purse - purse.Gold);
            SotorLog.Info($"Servant roads: his purse topped up for week {WeekNow} ({purse.Gold} gold).");
        }

        public static void OpenShop()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                if (s == null || !SotorMythicMenus.IsSanctum(s) || s.SettlementComponent == null || s.ItemRoster == null)
                {
                    SotorLog.Warn("Servant roads: his shop needs the Sanctum's settlement; not opened.");
                    return;
                }
                Restock(s, false);
                TopUpPurse(s.SettlementComponent);
                InventoryScreenHelper.OpenScreenAsTrade(s.ItemRoster, s.SettlementComponent, InventoryScreenHelper.InventoryCategoryType.None,
                    () => SotorBloodKeep.RefreshPartyAgents());
                SotorLog.Info($"Servant roads: his shop opened ({s.ItemRoster.Count} kind(s), purse {s.SettlementComponent.Gold}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: his shop failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void AddEstate(Hero lord, Equipment kit = null)
        {
            try
            {
                Settlement s = Sanctum;
                if (lord == null || s?.ItemRoster == null) return;
                kit = kit ?? lord.BattleEquipment;
                if (kit == null) return;
                var put = new List<string>();
                for (int i = 0; i < (int)EquipmentIndex.NumEquipmentSetSlots; i++)
                {
                    EquipmentElement e = kit[i];
                    if (e.IsEmpty || e.Item == null) continue;
                    s.ItemRoster.AddToCounts(e, 1);
                    put.Add(e.Item.StringId);
                    B?.SetValue(KEstate + e.Item.StringId, (B?.Get(KEstate + e.Item.StringId) ?? 0) + 1);
                }
                SotorLog.Info($"Servant roads: {lord.Name}'s estate on his shelf ({put.Count} piece(s): {string.Join(", ", put)}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: the estate sale failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string KEstate = "srv_estate:";

        public static bool LordKitOnShelf()
        {
            var b = B;
            ItemRoster shelf = Sanctum?.ItemRoster;
            if (b == null || shelf == null) return false;
            bool any = false;
            foreach (var kv in b.CountersStartingWith(KEstate).ToList())
            {
                ItemObject item = Item(kv.Key.Substring(KEstate.Length));
                int index = item == null ? -1 : shelf.FindIndexOfElement(new EquipmentElement(item));
                if (index < 0 || shelf.GetElementNumber(index) <= 0)
                {
                    b.RemoveCounter(kv.Key);
                    continue;
                }
                any = true;
            }
            return any;
        }

        private static readonly (string id, int count)[] HireStock =
        {
            ("sotor_crypt_warrior", 2), ("sotor_crypt_guard", 2), ("sotor_crypt_archer", 2),
        };

        public static bool HireOpen => ShopOpen && SotorSettings.EnableSkeletonArmies;

        private static Dictionary<string, int> ForHire()
        {
            var b = B;
            var stock = new Dictionary<string, int>();
            if (b == null) return stock;
            if (Get(KHireWeek) != WeekNow + 1)
            {
                foreach (var kv in b.CountersStartingWith(KHire)) b.RemoveCounter(kv.Key);
                foreach (var (id, count) in HireStock)
                    if (MBObjectManager.Instance.GetObject<CharacterObject>(id) != null) b.SetValue(KHire + id, count);
                Set(KHireWeek, WeekNow + 1);
            }
            foreach (var kv in b.CountersStartingWith(KHire))
                if (kv.Value > 0) stock[kv.Key.Substring(KHire.Length)] = kv.Value;
            return stock;
        }

        public static int ForHireCount() => ForHire().Values.Sum();

        private static int PriceOf(CharacterObject troop)
        {
            try { return Math.Max(1, (int)Campaign.Current.Models.PartyWageModel.GetTroopRecruitmentCost(troop, Hero.MainHero, false).ResultNumber); }
            catch { return 20 * Math.Max(1, troop?.Level ?? 1); }
        }

        internal static bool HireOption(MenuCallbackArgs args)
        {
            args.optionLeaveType = GameMenuOption.LeaveType.Recruit;
            if (!HireOpen || !SotorMythicMenus.IsSanctum(Settlement.CurrentSettlement)) return false;
            bool any = ForHireCount() > 0;
            return MenuHelper.SetOptionProperties(args, any, !any, SotorText.GetObject("sotor_servant_hire_none"));
        }

        internal static void OpenHire()
        {
            try
            {
                var party = MobileParty.MainParty;
                Hero me = Hero.MainHero;
                if (party == null || me == null || Game.Current?.GameStateManager == null) return;
                var start = ForHire();
                var his = TroopRoster.CreateDummyTroopRoster();
                var price = new Dictionary<string, int>();
                foreach (var kv in start)
                {
                    var troop = MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key);
                    if (troop == null) continue;
                    his.AddToCounts(troop, kv.Value);
                    price[kv.Key] = PriceOf(troop);
                }
                if (his.TotalManCount <= 0) return;
                int before = party.MemberRoster.TotalManCount;
                Func<TroopRoster, Dictionary<string, int>> left = r =>
                {
                    var n = new Dictionary<string, int>();
                    for (int i = 0; i < r.Count; i++)
                    {
                        TroopRosterElement e = r.GetElementCopyAtIndex(i);
                        if (e.Character == null || e.Number <= 0) continue;
                        n[e.Character.StringId] = (n.TryGetValue(e.Character.StringId, out int had) ? had : 0) + e.Number;
                    }
                    return n;
                };
                Func<Dictionary<string, int>, int> cost = now =>
                {
                    int gold = 0;
                    foreach (var kv in start)
                        gold += Math.Max(0, kv.Value - (now.TryGetValue(kv.Key, out int n) ? n : 0)) * (price.TryGetValue(kv.Key, out int p) ? p : 0);
                    return gold;
                };
                var state = Game.Current.GameStateManager.CreateState<TaleWorlds.CampaignSystem.GameState.PartyState>();
                state.IsDonating = false;
                state.PartyScreenMode = PartyScreenHelper.PartyScreenMode.Normal;
                var logic = new PartyScreenLogic();
                var data = PartyScreenLogicInitializationData.CreateBasicInitDataWithMainParty(
                    his, TroopRoster.CreateDummyTroopRoster(),
                    PartyScreenLogic.TransferState.Transferable, PartyScreenLogic.TransferState.NotTransferable,
                    PartyScreenLogic.TransferState.NotTransferable,
                    (character, type, side, leftOwner) => type == PartyScreenLogic.TroopType.Member && character != null && start.ContainsKey(character.StringId),
                    PartyScreenHelper.PartyScreenMode.Normal,
                    leftPartyName: SotorText.GetObject("sotor_servant_hire_left"),
                    partyPresentationDoneButtonDelegate: (leftMembers, leftPrisoners, rightMembers, rightPrisoners, taken, released, isForced, leftParty, rightParty) =>
                    {
                        var now = left(leftMembers);
                        int gold = cost(now);
                        var b = B;
                        if (b != null)
                        {
                            foreach (var kv in start) b.SetValue(KHire + kv.Key, Math.Min(kv.Value, now.TryGetValue(kv.Key, out int n) ? n : 0));
                        }
                        if (gold > 0) GiveGoldAction.ApplyBetweenCharacters(me, null, gold, false);
                        SotorLog.Info($"Servant roads: his children hired for {gold} gold ({ForHireCount()} left this week).");
                        return true;
                    },
                    partyPresentationDoneButtonConditionDelegate: (leftMembers, leftPrisoners, rightMembers, rightPrisoners, leftLimit, rightLimit) =>
                    {
                        var now = left(leftMembers);

                        foreach (var kv in now)
                        {
                            if (!start.TryGetValue(kv.Key, out int had) || kv.Value > had)
                                return new Tuple<bool, TextObject>(false, SotorText.GetObject("sotor_servant_hire_own"));
                        }
                        int men = rightMembers.TotalManCount;
                        if (men > party.Party.PartySizeLimit && men > before)
                            return new Tuple<bool, TextObject>(false, GameTexts.FindText("str_recruit_party_size_limit"));
                        int gold = cost(now);
                        if (gold > me.Gold)
                        {
                            var poor = SotorText.GetObject("sotor_servant_hire_cost");
                            poor.SetTextVariable("GOLD", gold);
                            poor.SetTextVariable("HAVE", me.Gold);
                            return new Tuple<bool, TextObject>(false, poor);
                        }
                        return new Tuple<bool, TextObject>(true, null);
                    },
                    isTroopUpgradesDisabled: true);
                logic.Initialize(data);
                state.PartyScreenLogic = logic;
                Game.Current.GameStateManager.PushState(state);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: his children for hire failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static string Describe()
        {
            Settlement n = NotesBarrow;
            return $"roads: notes {Notes} (barrow {n?.StringId ?? "-"}{(n != null && SotorRestlessCryptBehavior.IsCrypt(n) ? ", standing" : "")}), "
                   + $"taught {Get(KTaught)} (jab {Get(KTeachJab)}, next {NextRow()?.Id ?? "none"}), cache {Cache} (Mort {Get(KCacheMort)}, gem {Get(KGem)}), "
                   + $"shop week {Get(KShopWeek) - 1} (open {ShopOpen}), purse week {Get(KPurseWeek) - 1}, for hire {ForHireCount()}; {SotorLichBarrowTips.ConsoleStatus()}";
        }

        internal static string Console(SotorMythicPathBehavior b, string cmd, string arg)
        {
            switch (cmd)
            {
                case "roads":
                    return Describe();
                case "notes":
                    switch (arg)
                    {
                        case "offer": Set(KNotes, 0); return "His notes' offer on your next talk with him (stage 4, his meeting heard). " + Describe();
                        case "take": Set(KNotes, 1); TakeNotes(); return "Taken: " + Describe();
                        case "win":
                            Set(KNotes, 3);
                            Hero.MainHero?.PartyBelongedTo?.ItemRoster?.AddToCounts(Item(SotorPhylactery.ArcaneScrollId), NotesScrolls);
                            if (NotesBarrow != null) Quest?.Untrack(NotesBarrow);
                            return $"Won ({NotesScrolls} scrolls in your packs); they come up at Mort's stage 4 sign-off (the servant near), or past it his \"way past the due date\" line once.";
                        default: return "Usage: sotor.mythic_servant notes offer|take|win. " + Describe();
                    }
                case "teach":
                    if (arg == "jab") { Set(KTeachJab, 0); return "His jab again on the next \"Couldn't you teach me?\"."; }
                    if (arg == "warpstone")
                    {
                        MobileParty.MainParty?.ItemRoster?.AddToCounts(Item(SotorPhylactery.WarpstoneDustId), 240);
                        return "240 Warpstone in your packs (all eight spells and the lore).";
                    }
                    return $"Next: {NextRow()?.Id ?? "none"} for {NextRow()?.Cost ?? 0} Warpstone ({TeachRows().Count} row(s)). Usage: sotor.mythic_servant teach jab|warpstone";
                case "cache":
                    switch (arg)
                    {
                        case "offer":
                            Set(KCache, 0); Set(KGem, 0); Set(KCacheMort, 0);
                            return "The flagstone's offer on your next talk (stage 5, the list told: sotor.mythic_servant phyl 4). " + Describe();
                        case "yes": Set(KCache, 1); CacheYes(); Set(KGem, 0); return "Taken: " + Describe();
                        case "no": Set(KCache, 1); CacheNo(); Set(KGem, 0); return "Refused: " + Describe();
                        default: return "Usage: sotor.mythic_servant cache offer|yes|no. " + Describe();
                    }
                case "tips":
                    if (arg == "reset") return SotorLichBarrowTips.ConsoleReset();
                    return SotorLichBarrowTips.ConsoleStatus() + " Usage: sotor.mythic_servant tips reset";
                case "shop":
                {
                    Settlement s = Sanctum;
                    if (arg == "restock") { Set(KPurseWeek, 0); return s == null ? "No Sanctum." : $"Restocked: {Restock(s, true)} kind(s) put on, purse next opening."; }
                    if (arg == "estate")
                    {
                        Hero lord = Hero.AllAliveHeroes.FirstOrDefault(h => h.IsLord && h != Hero.MainHero && h.BattleEquipment != null && h.Clan != Clan.PlayerClan);
                        AddEstate(lord);
                        return lord == null ? "No lord to copy." : $"{lord.Name}'s kit copied onto his shelf (a test; the lord is untouched).";
                    }
                    return $"Shop open {ShopOpen} (risen, he lives in the Sanctum); {s?.ItemRoster?.Count ?? 0} kind(s) on the shelf, purse {s?.SettlementComponent?.Gold ?? 0}. "
                           + "Usage: sotor.mythic_servant shop restock|estate";
                }
                case "hire":
                    if (arg == "restock") Set(KHireWeek, 0);
                    return $"For hire: {ForHireCount()} (open {HireOpen}: risen, the skeleton armies on). Usage: sotor.mythic_servant hire restock";
                default:
                    return null;
            }
        }

        internal static void Forget(SotorMythicPathBehavior b)
        {
            if (b == null) return;
            Settlement notes = NotesBarrow;
            if (notes != null) Quest?.Untrack(notes);
            var me = SotorServantRoadsBehavior.Current;
            if (me != null) me.NotesBarrowId = "";
            _refused.Clear();
            foreach (string k in new[] { KNotes, KTeachJab, KTaught, KCache, KCacheMort, KGem, KGemMort, KShopMort, KShopWeek, KPurseWeek, KHireWeek })
                b.RemoveCounter(k);
            foreach (var kv in b.CountersStartingWith(KHire)) b.RemoveCounter(kv.Key);
            foreach (var kv in b.CountersStartingWith(KShelf)) b.RemoveCounter(kv.Key);
        }
    }

    public class SotorServantRoadsBehavior : CampaignBehaviorBase
    {
        public static SotorServantRoadsBehavior Current => Campaign.Current?.GetCampaignBehavior<SotorServantRoadsBehavior>();

        private string _notesBarrow = "";

        public string NotesBarrowId
        {
            get => _notesBarrow ?? "";
            set => _notesBarrow = value ?? "";
        }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => SotorServantRoads.CheckNotesBarrow("the session launched"));
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, () => SotorServantRoads.CheckNotesBarrow("the day"));
            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, AddMenuOptions);
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, SotorServantRoads.OnPlayerBattleEnded);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_srv_notes_barrow", ref _notesBarrow);
            if (_notesBarrow == null) _notesBarrow = "";
        }

        private void AddMenuOptions(CampaignGameStarter starter)
        {
            try
            {
                starter.AddGameMenuOption("hideout_place", "sotor_servant_hire", SotorText.Rendered("sotor_servant_hire_opt"),
                    SotorServantRoads.HireOption, args => SotorServantRoads.OpenHire(), false, 3, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant roads: the hire option could not be added ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
