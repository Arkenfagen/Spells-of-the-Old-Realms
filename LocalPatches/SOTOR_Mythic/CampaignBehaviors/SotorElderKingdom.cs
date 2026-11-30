using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorElderKingdom
    {
        public const string ClanId = "sotor_blood_dragon_order";
        public const string KingdomId = "sotor_blood_dragon_realm";

        public const string BannerCode = "11.116.142.1633.1633.814.959.0.1.0.122.20.41.600.600.766.766.0.0.0";

        public const uint Color1 = 0xFF8E1A20;
        public const uint Color2 = 0xFF211F1F;

        public const int OrderTier = 5;
        public const int OrderGold = 150000;

        public const float StayYears = 10f;

        private static readonly string[] CultureWishes = { "sotor_vampires", null , "empire", "vlandia" };

        public static Clan OrderClan
        {
            get
            {
                if (Campaign.Current == null) return null;
                string id = SotorBloodKissBehavior.Current?.ElderClanId;
                if (string.IsNullOrEmpty(id)) id = ClanId;
                return Clan.All.FirstOrDefault(c => c != null && c.StringId == id && !c.IsEliminated);
            }
        }

        public static Kingdom Realm
        {
            get
            {
                if (Campaign.Current == null) return null;
                string id = SotorBloodKissBehavior.Current?.ElderKingdomId;
                if (string.IsNullOrEmpty(id)) id = KingdomId;
                return Kingdom.All.FirstOrDefault(k => k != null && k.StringId == id && !k.IsEliminated);
            }
        }

        public static bool IsRealm(IFaction faction) => faction != null && faction == Realm;

        public static void CanKingdomBeDiscontinued(Kingdom kingdom, ref bool result)
        {
            try
            {
                if (!result || kingdom == null) return;

                if (SotorRoyalCourtship.IsAbsorbing(kingdom)) { result = false; return; }
                if (!IsRealm(kingdom)) return;
                result = false;
                SotorLog.Info($"Elder's kingdom: {kingdom.Name} holds no land; native would end it, vetoed.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder's kingdom: the discontinuation check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static Kingdom Ensure(Hero forLord)
        {
            try
            {
                Kingdom realm = Realm;
                Clan order = OrderClan;
                if (realm != null && order != null && order.Kingdom == realm && realm.RulingClan == order) return realm;

                Hero elder = SotorMentorHeroes.Elder();
                if (elder == null || !elder.IsAlive)
                {
                    SotorLog.Warn($"Elder's kingdom: the Elder ({SotorMentorDialogs.VampireId}) could not be found or made; no realm.");
                    return null;
                }

                CultureObject culture = (realm?.Culture != null ? realm.Culture : null) ?? order?.Culture ?? PickCulture(elder, forLord);
                Settlement home = PickHome(forLord);
                Banner banner = MakeBanner();
                if (culture == null || home == null || banner == null)
                {
                    SotorLog.Warn($"Elder's kingdom: cannot be made (culture={culture?.StringId}, home={home?.StringId}, banner={(banner != null)}).");
                    return null;
                }

                if (order == null)
                {
                    order = MakeClan(elder, culture, home, banner);
                    if (order == null) return null;
                }
                else if (order.Leader != elder)
                {
                    SotorLog.Warn($"Elder's kingdom: {order.Name} was led by {order.Leader?.Name}; the Elder leads it again.");
                    order.SetLeader(elder);
                }

                if (realm == null)
                {
                    realm = MakeKingdom(order, culture, home);
                }
                else if (order.Kingdom != realm || realm.RulingClan != order)
                {
                    if (order.Kingdom != realm) ChangeKingdomAction.ApplyByJoinToKingdom(order, realm, default(CampaignTime), false);
                    if (realm.RulingClan != order) ChangeRulingClanAction.Apply(realm, order);
                    SotorLog.Warn($"Elder's kingdom: {order.Name} put back at the head of {realm.Name}.");
                }
                return realm != null && order.Kingdom == realm ? realm : null;
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Elder's kingdom: making it failed ({ex.GetType().Name}): {ex.Message}\n{ex.StackTrace}");
                return null;
            }
        }

        private static Clan MakeClan(Hero elder, CultureObject culture, Settlement home, Banner banner)
        {
            Clan clan;
            try
            {
                clan = Clan.CreateClan(ClanId);
                SotorBloodKissBehavior.Current?.NoteElderIds(clan.StringId, null);
                clan.ChangeClanName(SotorText.GetObject("sotor_vp2_clan_name"), SotorText.GetObject("sotor_vp2_clan_short"));
                clan.Culture = culture;
                clan.Banner = banner;
                clan.Color = Color1;
                clan.Color2 = Color2;
                clan.IsNoble = true;

                clan.SetInitialHomeSettlement(home);
                Clan was = elder.Clan;
                clan.SetLeader(elder);
                SotorLog.Info($"Elder's kingdom: clan {clan.Name} ({clan.StringId}) made, led by {elder.Name} (was in {was?.StringId ?? "no clan"}, "
                              + $"state {elder.HeroState}), culture {culture.StringId}, home {home.Name}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Elder's kingdom: making the clan failed ({ex.GetType().Name}): {ex.Message}\n{ex.StackTrace}");
                return null;
            }

            try
            {
                int renown = Campaign.Current.Models.ClanTierModel.GetRequiredRenownForTier(OrderTier);
                if (clan.Renown < renown) clan.AddRenown(renown - clan.Renown, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder's kingdom: the clan's renown was not set ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {
                CampaignEventDispatcher.Instance?.OnClanCreated(clan, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder's kingdom: OnClanCreated threw ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {
                if (elder.Gold < OrderGold) GiveGoldAction.ApplyBetweenCharacters(null, elder, OrderGold - elder.Gold, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder's kingdom: the order's gold was not given ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Elder's kingdom: {clan.Name} tier {clan.Tier}, renown {clan.Renown:0}, gold {clan.Gold}.");
            return clan;
        }

        private static Kingdom MakeKingdom(Clan order, CultureObject culture, Settlement home)
        {
            Kingdom realm = Kingdom.CreateKingdom(KingdomId);
            SotorBloodKissBehavior.Current?.NoteElderIds(null, realm.StringId);
            Banner banner = MakeBanner() ?? order.Banner;
            realm.InitializeKingdom(SotorText.GetObject("sotor_vp2_kingdom_name"), SotorText.GetObject("sotor_vp2_kingdom_short"),
                culture, banner, Color1, Color2, home, SotorText.GetObject("sotor_vp2_kingdom_text"),
                SotorText.GetObject("sotor_vp2_kingdom_title"), SotorText.GetObject("sotor_vp2_kingdom_ruler_title"));

            ChangeKingdomAction.ApplyByCreateKingdom(order, realm, false);
            try
            {
                CampaignEventDispatcher.Instance?.OnKingdomCreated(realm);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder's kingdom: OnKingdomCreated threw ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Elder's kingdom: {realm.Name} ({realm.StringId}) made, ruled by {realm.Leader?.Name} of {realm.RulingClan?.Name}, "
                          + $"culture {culture.StringId}, home {home.Name}; at war with {realm.FactionsAtWarWith.Count} faction(s).");
            return realm;
        }

        private static Banner MakeBanner()
        {
            try
            {
                return new Banner(BannerCode);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder's kingdom: TOR's Blood Dragon banner did not read ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private static CultureObject PickCulture(Hero elder, Hero lord)
        {
            var tried = new List<string>();
            foreach (string wish in CultureWishes)
            {
                CultureObject culture = wish == null ? elder?.Culture : MBObjectManager.Instance.GetObject<CultureObject>(wish);
                if (UsableCulture(culture, out string why))
                {
                    if (tried.Count > 0) SotorLog.Info($"Elder's kingdom: culture {culture.StringId} (passed over: {string.Join("; ", tried)}).");
                    return culture;
                }
                tried.Add($"{wish ?? "the Elder's"}={culture?.StringId ?? "missing"} ({why})");
            }
            foreach (CultureObject culture in new[] { lord?.Clan?.Culture, lord?.Culture })
            {
                if (UsableCulture(culture, out string why))
                {
                    SotorLog.Info($"Elder's kingdom: culture {culture.StringId}, the lord's (passed over: {string.Join("; ", tried)}).");
                    return culture;
                }
            }
            CultureObject any = MBObjectManager.Instance.GetObjectTypeList<CultureObject>()?.FirstOrDefault(c => c.IsMainCulture && UsableCulture(c, out _));
            SotorLog.Warn($"Elder's kingdom: culture {any?.StringId ?? "none"}, the first main culture (passed over: {string.Join("; ", tried)}).");
            return any;
        }

        private static bool UsableCulture(CultureObject culture, out string why)
        {
            why = null;
            if (culture == null) why = "missing";
            else if (!culture.CanHaveSettlement) why = "can_have_settlement is false";
            else if (culture.DefaultPartyTemplate == null) why = "no default party template";
            else if (culture.VassalRewardTroopsPartyTemplate == null) why = "no vassal reward troops";
            else if (culture.Townsman == null || culture.Townswoman == null) why = "no townsfolk";
            else if (culture.BasicTroop == null) why = "no basic troop";
            else if (culture.DefaultPolicyList == null) why = "no policy list";
            return why == null;
        }

        private static Settlement PickHome(Hero lord)
        {
            foreach (Settlement s in new[] { lord?.HomeSettlement, lord?.Clan?.HomeSettlement, Settlement.CurrentSettlement, Hero.MainHero?.HomeSettlement })
            {
                if (s != null && (s.IsTown || s.IsCastle)) return s;
            }
            return Town.AllTowns?.FirstOrDefault()?.Settlement;
        }

        public static void KeepPeaceWithPlayer()
        {
            try
            {
                Kingdom realm = Realm;
                IFaction mine = Hero.MainHero?.MapFaction;
                if (realm == null || mine == null || mine == realm || !realm.IsAtWarWith(mine)) return;
                MakePeaceAction.Apply(realm, mine);
                SotorLog.Info($"Elder kingdom: {realm.Name} was at war with {mine.Name}; peace made (the Order never fights its own).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder kingdom: keeping the peace failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static TextObject RealmName => Realm?.Name ?? SotorText.GetObject("sotor_vp2_kingdom_name");

        public static Banner SceneBanner() => SotorOrderBannerArt.Make(BannerCode) ?? Realm?.Banner ?? MakeBanner();

        public static void HandToPlayer()
        {
            SotorLog.Info($"Elder's kingdom: HandToPlayer called, not built yet (realm {Realm?.StringId ?? "none"}).");
        }

        public static string Describe()
        {
            Kingdom realm = Realm;
            Clan order = OrderClan;
            return realm == null ? "no realm yet"
                : $"{realm.Name} ({realm.StringId}), ruler {realm.Leader?.Name}, {realm.Clans.Count} clan(s), {realm.Settlements.Count} settlement(s), "
                  + $"order clan {order?.StringId}, at war with {realm.FactionsAtWarWith.Count}";
        }
    }

    public class SotorElderJoinScene : SceneNotificationData
    {
        private const int Audience = 5;
        private readonly Hero _thrall;
        private readonly Banner _banner;
        private readonly TextObject _title;

        public SotorElderJoinScene(Hero thrall, Banner banner, TextObject title)
        {
            _thrall = thrall;
            _banner = banner;
            _title = title;
        }

        public override string SceneID => "scn_cutscene_factionjoin";

        public override TextObject TitleText => _title;

        public override RelevantContextType RelevantContext => RelevantContextType.Any;

        public override Banner[] GetBanners()
        {
            return _banner == null ? Array.Empty<Banner>() : new[] { _banner, _banner };
        }

        internal static bool PlayerRules
        {
            get
            {
                if (SotorBloodPath.AtLeast(SotorBloodPath.Ascended)) return true;
                Hero elder = SotorMentorHeroes.Elder(false);
                return elder == null || !elder.IsAlive;
            }
        }

        public override SceneNotificationCharacter[] GetSceneNotificationCharacters()
        {
            var list = new List<SceneNotificationCharacter>();
            var seen = new HashSet<Hero>();
            if (_thrall?.CharacterObject != null && seen.Add(_thrall)) list.Add(Dressed(_thrall));
            Hero elder = SotorMentorHeroes.Elder(false);
            Hero main = Hero.MainHero;
            bool elderHere = elder != null && elder.IsAlive && elder.CharacterObject != null;
            if (PlayerRules)
            {

                if (main?.CharacterObject != null && seen.Add(main)) list.Add(Dressed(main));
                if (elderHere && seen.Add(elder)) list.Add(Dressed(elder));
            }
            else
            {

                if (elderHere && seen.Add(elder)) list.Add(Seated(elder));

                if (main?.CharacterObject != null && seen.Add(main)) list.Add(Dressed(main));
            }
            var audience = new List<Hero>();
            audience.AddRange(SotorBloodPath.TurnedLords());
            foreach (Hero hero in audience)
            {
                if (list.Count > Audience) break;
                if (hero == null || !hero.IsAlive || hero.IsChild || hero.IsPrisoner || hero.CharacterObject == null || !seen.Add(hero)) continue;
                list.Add(Dressed(hero));
            }
            return list.ToArray();
        }

        private static SceneNotificationCharacter Dressed(Hero hero)
        {
            Equipment gear = Armor(hero);
            return CampaignSceneNotificationHelper.CreateNotificationCharacterFromHero(hero, gear);
        }

        internal static Equipment Armor(Hero hero, bool keepHelmet = false)
        {
            Equipment source = hero.BattleEquipment;
            if (source == null || source[EquipmentIndex.Body].IsEmpty) source = hero.CivilianEquipment ?? source;
            Equipment gear = source?.Clone() ?? new Equipment();
            CampaignSceneNotificationHelper.RemoveWeaponsFromEquipment(ref gear, !keepHelmet);
            return gear;
        }

        private const float SeatedHeight = 0.5f;

        private static SceneNotificationCharacter Seated(Hero hero)
        {

            Equipment gear = Armor(hero, true);
            BodyProperties body = hero.BodyProperties;
            try
            {
                var face = TaleWorlds.MountAndBlade.FaceGenerationParams.Create();
                TaleWorlds.MountAndBlade.MBBodyProperties.GetParamsFromKey(ref face, body, false, false);
                face.HeightMultiplier = SeatedHeight;
                TaleWorlds.MountAndBlade.MBBodyProperties.ProduceNumericKeyWithParams(face, false, false, ref body);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder join scene: {hero.Name} keeps his own height ({ex.GetType().Name}): {ex.Message}");
                return CampaignSceneNotificationHelper.CreateNotificationCharacterFromHero(hero, gear);
            }
            uint color1 = hero.MapFaction?.Color ?? uint.MaxValue, color2 = hero.MapFaction?.Color2 ?? uint.MaxValue;
            return new SceneNotificationCharacter(hero.CharacterObject, gear, body, false, color1, color2, false);
        }
    }
}
