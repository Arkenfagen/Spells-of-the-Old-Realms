using System;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServantCompanion
    {
        public const string KGemGiven = "srv_gem_given";
        public const string KReleased = "srv_released";
        public const string KRoadTalks = "srv_comp_talks";
        public const string KGemLine = "srv_comp_gem";
        public const string KAfterDay = "srv_comp_after";
        public const string KTitle = "srv_title";
        public const string GemId = "sotor_stephano_phylactery";

        private const float RibbonOdds = 0.25f;
        private const int RibbonEveryDays = 7;

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static int Get(string key) => B?.Get(key) ?? 0;

        private static void Set(string key, int value) => B?.SetValue(key, value);

        private static Hero Him => SotorServant.Find();

        public static bool IsLesserLich
        {
            get
            {
                Hero h = Him;
                return h != null && h.IsAlive && SotorServantInterlude.Ending == SotorServantInterlude.EndRisen;
            }
        }

        public static bool Released => Get(KReleased) > 0;

        public static bool Bound
        {
            get
            {
                Hero h = Him;
                return IsLesserLich && !Released && h.Clan != null && h.Clan == Clan.PlayerClan;
            }
        }

        public static bool WithYou
        {
            get
            {
                Hero h = Him;
                return Bound && h != null && !h.IsPrisoner && h.PartyBelongedTo == MobileParty.MainParty;
            }
        }

        internal static bool Shielded(Hero hero) =>
            hero != null && hero.StringId == SotorServant.Id && Bound && SotorMentorHeroes.StoryDeathOf != hero.StringId;

        public static bool TitleDue => IsLesserLich && !Released && Get(KTitle) == 0;

        public static bool TitleGiven => Get(KTitle) > 0;

        internal static void TitleSaid()
        {
            Set(KTitle, 1);
            Hero h = Him;
            if (h != null) SotorServant.ApplyName(h);
            SotorLog.Info($"Servant companion: he asked to be Master Lich and Mort made him the Servant Lich; named '{h?.Name}'.");
        }

        public static bool SweeperDue
        {
            get
            {
                var b = B;
                return b != null && b.Path == SotorPath.Lich && !string.IsNullOrEmpty(b.SanctumId) && SotorServantInterlude.Over
                       && !SotorServant.CompanionAtBroom;
            }
        }

        internal static void OnBound(string why, bool gemNow = true)
        {
            Hero h = Him;
            if (h == null || !h.IsAlive) return;
            try { SotorBloodEnd.TakeCompanion(h, "the servant's rite, " + why); }
            catch (Exception ex) { SotorLog.Warn($"Servant companion: he could not join you ({ex.GetType().Name}): {ex.Message}"); }
            if (gemNow) GiveGem(why);
            else SotorLog.Info("Servant companion: his gem waits for his line (bind_fee).");
            EnsureSpellcraft("his rite, " + why);
            SotorServant.ApplyName(h);
            SotorLog.Info($"Servant companion: {h.Name} is a lesser lich of your clan ({why}); in your party: {h.PartyBelongedTo == MobileParty.MainParty}.");
        }

        public static int GemsHeld()
        {
            var roster = PartyBase.MainParty?.ItemRoster;
            if (roster == null) return 0;
            int n = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                ItemRosterElement e = roster.GetElementCopyAtIndex(i);
                if (e.EquipmentElement.Item?.StringId == GemId) n += e.Amount;
            }
            return n;
        }

        internal static void SayReceived(ItemObject item)
        {
            if (item == null) return;
            try
            {
                TaleWorlds.Localization.TextObject t = SotorText.GetObject("sotor_servant_item_received");
                t.SetTextVariable("ITEM", item.Name);
                InformationManager.DisplayMessage(new InformationMessage(t.ToString(), Colors.Magenta));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: the chat line for {item.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void GiveGem(string why)
        {
            try
            {
                if (!Bound) return;
                if (GemsHeld() > 0)
                {
                    Set(KGemGiven, 1);
                    return;
                }
                ItemObject gem = MBObjectManager.Instance.GetObject<ItemObject>(GemId);
                if (gem == null)
                {
                    SotorLog.Warn($"Servant companion: the item {GemId} is missing; no gem ({why}).");
                    return;
                }
                PartyBase.MainParty?.ItemRoster.AddToCounts(new EquipmentElement(gem, null, null, true), 1);
                Set(KGemGiven, 1);
                SayReceived(gem);
                SotorLog.Info($"Servant companion: his gem is in your packs, a quest item ({why}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: the gem could not be given ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void TakeGem(string why)
        {
            try
            {
                var roster = PartyBase.MainParty?.ItemRoster;
                if (roster == null) return;
                int taken = 0;
                for (int i = roster.Count - 1; i >= 0; i--)
                {
                    ItemRosterElement e = roster.GetElementCopyAtIndex(i);
                    if (e.EquipmentElement.Item?.StringId != GemId || e.Amount <= 0) continue;
                    roster.AddToCounts(e.EquipmentElement, -e.Amount);
                    taken += e.Amount;
                }
                if (taken > 0) SotorLog.Info($"Servant companion: his gem taken from your packs ({why}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: the gem could not be taken ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void CheckGem(string when)
        {
            try
            {
                if (Bound)
                {
                    if (GemsHeld() == 0)
                    {
                        GiveGem("put back, " + when);
                    }
                    return;
                }
                if ((Released || (Get(KGemGiven) > 0 && !IsLesserLich)) && GemsHeld() > 0) TakeGem("he is gone, " + when);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: the gem check failed ({when}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        public const int LesserLichSpellcraft = 300;

        internal static void EnsureSpellcraft(string when)
        {
            try
            {
                Hero h = Him;
                if (h == null || !IsLesserLich) return;
                SkillObject magic = SOTOR.AbilitySystem.SotorSkills.Spellcraft;
                if (magic == null || h.GetSkillValue(magic) >= LesserLichSpellcraft) return;
                h.SetSkillValue(magic, LesserLichSpellcraft);
                SotorLog.Info($"Servant companion: {h.Name}'s Spellcraft raised to {LesserLichSpellcraft} ({when}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: his Spellcraft was not set ({when}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string KReleaseOffer = "srv_release_offer";

        public static bool ReleaseOfferDue => Bound && Get(KReleaseOffer) == 0;

        internal static void ReleaseOffered()
        {
            Set(KReleaseOffer, 1);
            SotorLog.Info("Servant companion: you offered him his gem back; he stays (the option is gone for good).");
        }

        public static void Release(string why)
        {
            Hero h = Him;
            if (h == null || !h.IsAlive || !Bound) return;
            TakeGem(why);
            Set(KReleased, 1);
            try
            {
                MobileParty party = h.PartyBelongedTo;
                if (party != null)
                {
                    if (party.LeaderHero == h && party != MobileParty.MainParty) party.RemovePartyLeader();
                    party.MemberRoster.AddToCounts(h.CharacterObject, -1);
                }
                if (h.IsPrisoner) EndCaptivityAction.ApplyByEscape(h);
                if (h.GovernorOf != null) ChangeGovernorAction.RemoveGovernorOf(h);
                if (h.CurrentSettlement != null) LeaveSettlementAction.ApplyForCharacterOnly(h);
                DisableHeroAction.Apply(h);
                h.Clan = null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: his release did not finish ({why}; {ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Servant companion: {h.Name} is free, his debt paid, and gone for good ({why}; {h.HeroState}, clan {h.Clan?.StringId ?? "-"}).");
        }

        private const string G = "sotor_srv_road";
        private const string Close = "close_window";
        private const string Hub = G + "_hub", BarrowA = G + "_barrow_a", ShopA = G + "_shop_a";
        private const int P = 720;

        private static bool _roadTalk, _askedTip;

        private static bool RoadTalk() => _roadTalk && CharacterObject.OneToOneConversationCharacter?.StringId == SotorServant.Id;

        private static bool Begin()
        {
            _askedTip = false;
            return true;
        }

        public static bool RoadShopOpen => Bound && !string.IsNullOrEmpty(B?.SanctumId);

        internal static void AddMenuOptions(CampaignGameStarter starter)
        {
            foreach (string menu in new[] { "town", "castle", "village" })
            {
                try
                {

                    starter.AddGameMenuOption(menu, "sotor_srv_road_talk_" + menu, SotorText.Get("sotor_servant_comp_opt_talk"),
                        args =>
                        {
                            if (!WithYou) return false;
                            MBTextManager.SetTextVariable("SERVANT_NAME", Him?.Name ?? TextObject.GetEmpty());
                            args.optionLeaveType = GameMenuOption.LeaveType.Conversation;
                            return true;
                        },
                        args => OpenRoadTalk(),
                        false, 4, false);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant companion: the talk option could not be added to {menu} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        internal static void OpenRoadTalk()
        {
            Hero h = Him;
            if (h?.CharacterObject == null || !WithYou) return;
            try
            {
                _roadTalk = true;
                CampaignMapConversation.OpenConversation(
                    new ConversationCharacterData(CharacterObject.PlayerCharacter, PartyBase.MainParty),
                    new ConversationCharacterData(h.CharacterObject, null, true, true));
                SotorLog.Info("Servant companion: his road talk opened.");
            }
            catch (Exception ex)
            {
                _roadTalk = false;
                SotorLog.Warn($"Servant companion: his road talk could not open ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void OnTalkEnded() => _roadTalk = false;

        private static bool GemLineDue() => Get(KGemLine) == 0 && Get(KRoadTalks) >= 1;

        private static void Talked() => Set(KRoadTalks, Get(KRoadTalks) + 1);

        internal static void AddDialogs(CampaignGameStarter s)
        {

            _roadTalk = false;

            s.AddDialogLine(G + "_gem", "start", Hub, SotorText.Get("sotor_servant_comp_gem"),
                () => RoadTalk() && GemLineDue() && Begin(), () => { Set(KGemLine, 1); Talked(); }, P + 1);
            s.AddDialogLine(G + "_hello", "start", Hub, SotorText.Get("sotor_servant_comp_hello"),
                () => RoadTalk() && Begin(), Talked, P);

            s.AddDialogLine(G + "_lair_1", "start", G + "_lair_p", SotorText.Get("sotor_servant_lair_1"),
                () => RoadTalk() && SotorServant.LairDue && Begin(), () => { SotorServant.LairSaid("his road talk"); Talked(); }, P + 2);
            s.AddPlayerLine(G + "_p_lair", G + "_lair_p", G + "_lair_2", SotorText.Get("sotor_servant_p_lair"), null, null, 101);
            s.AddDialogLine(G + "_lair_2", G + "_lair_2", Hub, SotorText.Get("sotor_servant_lair_2"), null, null, P);
            s.AddPlayerLine(G + "_lair_back", G + "_lair_p", Close, SotorText.Get("sotor_servant_p_back"), null, null, 90);

            s.AddPlayerLine(G + "_p_barrow", Hub, BarrowA, SotorText.Get("sotor_servant_p_barrow"),
                () => !_askedTip && SotorServantRoads.TipsOffered, () => { _askedTip = true; SotorServantRoads.AskTip(); }, 103);
            s.AddDialogLine(G + "_barrow_new_1", BarrowA, Hub, SotorText.Get("sotor_servant_barrow_new_1"),
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.New && SotorServantRoads.TipHoard, null, P);
            s.AddDialogLine(G + "_barrow_new_2", BarrowA, Hub, SotorText.Get("sotor_servant_barrow_new_2"),
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.New && !SotorServantRoads.TipHoard, null, P);
            s.AddDialogLine(G + "_barrow_standing", BarrowA, Hub, SotorText.Get("sotor_servant_barrow_standing"),
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.Standing, null, P);
            s.AddDialogLine(G + "_barrow_none", BarrowA, Hub, SotorText.Get("sotor_servant_barrow_none"), null, null, P - 1);

            s.AddPlayerLine(G + "_p_shop", Hub, ShopA, SotorText.Get("sotor_servant_p_shop"), () => RoadShopOpen, null, 102);

            s.AddDialogLine(G + "_shop_open", ShopA, G + "_shop_go", SotorText.Get("sotor_servant_shop_road"), null, null, P);
            s.AddDialogLine(G + "_shop_go", G + "_shop_go", Close, SotorText.Get("sotor_servant_shop_done"), null, SotorServantRoads.OpenShopOnTheRoad, P);

            s.AddPlayerLine(G + "_p_back", Hub, Close, SotorText.Get("sotor_servant_p_back"), null, null, 90);
            SotorLog.Info("Servant companion: his road talk is in (comp_hello, his tips, his shelf).");
        }

        internal static void OnPlayerBattleEnded(MapEvent mapEvent)
        {
            try
            {
                Hero h = Him;
                if (mapEvent == null || !Bound || h == null || h.PartyBelongedTo != MobileParty.MainParty) return;
                bool won = mapEvent.HasWinner && mapEvent.PlayerSide == mapEvent.WinningSide;
                if (!won) return;
                int today = (int)CampaignTime.Now.ToDays;
                int last = Get(KAfterDay) - 1;
                if (last >= 0 && today - last < RibbonEveryDays) return;
                if (MBRandom.RandomFloat >= RibbonOdds) return;
                Set(KAfterDay, today + 1);
                MBInformationManager.AddQuickInformation(SotorText.GetObject("sotor_servant_comp_after"), 4500, h.CharacterObject, null, "");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant companion: his after battle line failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static string Describe()
        {
            Hero h = Him;
            return $"companion: lesser lich {IsLesserLich}, bound {Bound}, with you {WithYou}, released {Released}, gem given {Get(KGemGiven)}, "
                   + $"gems held {GemsHeld()}, road talks {Get(KRoadTalks)}, comp_gem {Get(KGemLine)}, title {Get(KTitle)}, sweeper due {SweeperDue}; "
                   + $"{(h == null ? "no hero" : $"'{h.Name}', {h.HeroState}, clan {h.Clan?.StringId ?? "-"}, party {h.PartyBelongedTo?.StringId ?? "-"}, kind {SotorMythicGifts.KindOf(h)}")}";
        }

        internal static void Forget(SotorMythicPathBehavior b)
        {
            if (b == null) return;
            foreach (string k in new[] { KGemGiven, KReleased, KRoadTalks, KGemLine, KAfterDay, KTitle, KReleaseOffer }) b.RemoveCounter(k);
        }

        internal static string Console(SotorMythicPathBehavior b, string cmd, string arg)
        {
            switch (cmd)
            {
                case "gem":
                    if (arg == "give")
                    {
                        if (!IsLesserLich) return "He is not a lesser lich (sotor.mythic_servant rise first). " + Describe();
                        GiveGem("the console");
                        return "Given: " + Describe();
                    }
                    if (arg == "take")
                    {
                        TakeGem("the console");
                        return "Taken (while he serves, the next day's check puts it back): " + Describe();
                    }
                    return "Usage: sotor.mythic_servant gem give|take. " + Describe();
                case "companion":
                {
                    Hero h = Him;
                    if (IsLesserLich && h != null && !Released && h.PartyBelongedTo == null && !h.IsPrisoner) OnBound("the console");
                    return Describe();
                }
                case "release":
                    if (!Bound) return "He is not yours to release. " + Describe();
                    Release("the console");
                    return "Released: " + Describe();
                case "sweeper":
                    return $"The Sanctum's sweeper: {(SweeperDue ? "a plain skeleton at his broom (he is released or dead)" : SotorServant.AtHisBroom ? "he sweeps himself" : "nobody yet")}. " + Describe();
                case "title":
                    if (arg == "reset")
                    {
                        b.RemoveCounter(KTitle);
                        return $"His title exchange is owed again: due {TitleDue} (a lesser lich, not released); it plays on your next Sanctum "
                               + "talk with him or Mort while both are there. " + Describe();
                    }
                    if (arg == "give")
                    {
                        if (!IsLesserLich) return "He is not a lesser lich (sotor.mythic_servant rise first). " + Describe();
                        TitleSaid();
                        return "Heard (the exchange skipped): " + Describe();
                    }
                    return $"His title exchange: heard {TitleGiven}, due {TitleDue}. Usage: sotor.mythic_servant title [give|reset]. " + Describe();
                default:
                    return null;
            }
        }
    }

    public class SotorServantCompanionBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, starter =>
            {
                try { SotorServantCompanion.AddDialogs(starter); }
                catch (Exception ex) { SotorLog.Warn($"Servant companion: his road talk could not be added ({ex.GetType().Name}): {ex.Message}"); }
                SotorServantCompanion.CheckGem("the session launched");
                SotorServantCompanion.EnsureSpellcraft("the session launched");
                SotorLog.Info("Servant companion: " + SotorServantCompanion.Describe());
            });
            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, starter =>
            {
                SotorServantCompanion.AddMenuOptions(starter);
                SotorServantChase.AddMenuOption(starter);
            });
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, () =>
            {
                SotorServantCompanion.CheckGem("the day");
                SotorServantCompanion.EnsureSpellcraft("the day");
            });
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, SotorServantCompanion.OnPlayerBattleEnded);
            CampaignEvents.ConversationEnded.AddNonSerializedListener(this, agents => SotorServantCompanion.OnTalkEnded());
        }

        public override void SyncData(IDataStore dataStore)
        {
        }
    }
}
