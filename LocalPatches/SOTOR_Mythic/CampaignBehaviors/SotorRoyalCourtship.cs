using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    internal static class SotorRoyalCourtship
    {
        public const string BelovedPrefix = "bp_beloved:", HitPrefix = "bp_hit:", HitAtPrefix = "bp_hit_at:";

        private static SotorMythicPathBehavior Record => SotorMythicPathBehavior.Current;

        internal static Kingdom Realm => Clan.PlayerClan?.Kingdom;
        internal static Hero King => Realm?.Leader;
        internal static Hero Queen => King?.Spouse;

        public const string KKingRoad = "bp_king_road";

        internal static bool PlayerRules => Realm != null && Realm.RulingClan == Clan.PlayerClan;

        internal static System.Collections.Generic.List<Kingdom> RoyalRealms()
        {
            Kingdom mine = Realm;
            return Kingdom.All.Where(k => k != null && !k.IsEliminated && k != mine && k.RulingClan != null
                                          && k.RulingClan != Clan.PlayerClan && !SotorElderKingdom.IsRealm(k) && k.Settlements.Count > 0).ToList();
        }

        internal static bool RoyalHouseStands => RoyalRealms().Count > 0;

        internal static bool KingRoad => PlayerRules && SotorBloodPath.Flag(KKingRoad) && RoyalHouseStands;

        internal static Kingdom TargetRealm
        {
            get
            {
                if (!KingRoad) return null;
                foreach (Hero h in new[] { SotorBloodPath.Bride(), PromisedTo, Saved(BelovedPrefix) })
                {
                    Kingdom k = RealmOf(h);
                    if (k != null) return k;
                }
                return null;
            }
        }

        internal static bool Courting => SotorBloodPath.OnPath && SotorBloodPath.Step == SotorBloodPath.RoyalOrders
                                         && Realm != null && !Clan.PlayerClan.IsUnderMercenaryService
                                         && (Realm.RulingClan != Clan.PlayerClan || KingRoad);

        internal static bool RoyalStage => SotorBloodPath.OnPath && SotorBloodPath.Step >= SotorBloodPath.RoyalOrders
                                           && SotorBloodPath.Step < SotorBloodPath.WeddingDone;

        internal static bool IsRoyalBlood(Hero h) => RealmOf(h) != null;

        internal static Kingdom RealmOf(Hero h)
        {
            if (h == null) return null;
            if (!KingRoad) return IsRoyalBloodOf(h, Realm) ? Realm : null;
            var realms = RoyalRealms();
            foreach (Kingdom k in realms) if (h.Clan != null && h.Clan == k.RulingClan) return k;
            foreach (Kingdom k in realms) if (IsRoyalBloodOf(h, k)) return k;
            return null;
        }

        private static bool IsRoyalBloodOf(Hero h, Kingdom realm)
        {
            Clan royal = realm?.RulingClan;
            Hero king = realm?.Leader;
            if (h == null || royal == null) return false;
            if (h.Clan == royal) return true;
            if (h.Father?.Clan == royal || h.Mother?.Clan == royal) return true;
            if (king != null && (h.Father == king || h.Mother == king)) return true;
            return king != null && h.Father != null && h.Father == king.Father;
        }

        internal static bool IsRoyalTarget(Hero h)
        {
            Hero me = Hero.MainHero;
            if (h == null || me == null || h == me || !h.IsAlive || h.IsChild || !h.IsLord || h.IsPrisoner
                || h.IsFemale == me.IsFemale || h.Clan == Clan.PlayerClan)
                return false;
            Kingdom realm = RealmOf(h);
            if (realm == null || h == realm.Leader || h == realm.Leader?.Spouse) return false;
            return !KingRoad || (!h.IsKingdomLeader && h.Spouse?.IsKingdomLeader != true);
        }

        internal static bool MayCourtMarried(Hero h) =>
            Courting && Hero.MainHero?.Spouse == null && IsRoyalTarget(h) && h.Spouse != null && h.Spouse.IsAlive;

        internal static bool MayCourtRoyal(Hero h) => Courting && Hero.MainHero?.Spouse == null && IsRoyalTarget(h);

        internal static string WhyNot(Hero h)
        {
            if (!SotorBloodPath.OnPath) return "not on the Path of Blood";
            if (SotorBloodPath.Step != SotorBloodPath.RoyalOrders) return $"the story is at step {SotorBloodPath.Step}, not the royal orders ({SotorBloodPath.RoyalOrders})";
            if (Realm == null) return "you serve no kingdom";
            if (Realm.RulingClan == Clan.PlayerClan && !KingRoad)
                return SotorBloodPath.Flag(KKingRoad) ? "you rule your kingdom and no other royal house stands" : "you rule your kingdom (the king's road not taken)";
            if (Clan.PlayerClan.IsUnderMercenaryService) return "you are a mercenary";
            if (Hero.MainHero?.Spouse != null) return "you are married";
            if (h == King || h == Queen) return "the king or the queen";
            if (!IsRoyalBlood(h)) return KingRoad ? "not of another realm's royal blood (the king's road)" : $"not of {Realm.RulingClan?.Name}'s blood (your king's house)";
            Kingdom of = RealmOf(h);
            if (h == of?.Leader || h == of?.Leader?.Spouse) return $"the king or the queen of {of.Name}";
            if (KingRoad && (h.IsKingdomLeader || h.Spouse?.IsKingdomLeader == true)) return "a king or a queen (the king's road)";
            if (h.IsFemale == Hero.MainHero.IsFemale) return "the same sex as you";
            if (h.IsChild || !h.IsLord || h.IsPrisoner) return "a child, not a lord, or a prisoner";
            if (h.Spouse == null || !h.Spouse.IsAlive) return null;
            return MayCourtMarried(h) ? null : "unknown";
        }

        internal static bool Agreed(Hero h) =>
            h != null && Romance.GetRomanticLevel(Hero.MainHero, h) == Romance.RomanceLevelEnum.CoupleAgreedOnMarriage;

        private static Hero Saved(string prefix)
        {
            var r = Record;
            if (r == null) return null;
            foreach (var kv in r.CountersStartingWith(prefix))
            {
                if (kv.Value <= 0) continue;
                Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(kv.Key.Substring(prefix.Length));
                if (h != null) return h;
            }
            return null;
        }

        private static void Save(string prefix, Hero h)
        {
            var r = Record;
            if (r == null) return;
            foreach (var kv in r.CountersStartingWith(prefix).ToList()) r.SetValue(kv.Key, 0);
            if (h != null) r.SetValue(prefix + h.StringId, 1);
        }

        internal static Hero Beloved
        {
            get
            {
                Hero b = Saved(BelovedPrefix);
                return b != null && b.IsAlive && IsRoyalTarget(b) && Agreed(b) ? b : null;
            }
        }

        internal static Hero Obstacle
        {
            get
            {
                Hero b = Beloved;
                return b?.Spouse != null && b.Spouse.IsAlive ? b.Spouse : null;
            }
        }

        internal static Hero HitTarget
        {
            get
            {
                if (!Courting) return null;
                Hero t = Saved(HitPrefix);
                Hero o = Obstacle;
                return t != null && o != null && t == o ? t : null;
            }
        }

        internal static bool HitAccepted => HitTarget != null;

        private static Settlement _offered;

        internal static Settlement HitSettlement
        {
            get
            {
                if (HitTarget == null) return null;
                var r = Record;
                if (r == null) return null;
                foreach (var kv in r.CountersStartingWith(HitAtPrefix))
                    if (kv.Value > 0) return Settlement.Find(kv.Key.Substring(HitAtPrefix.Length));
                return null;
            }
        }

        private const int NearbyChoices = 4;
        private static Hero _offeredFor;

        internal static Settlement OfferSettlement()
        {
            Hero o = Obstacle;
            if (_offered != null && _offeredFor == o && !_offered.IsUnderSiege)
            {
                MBTextManager.SetTextVariable("SETTLEMENT", _offered.Name);
                return _offered;
            }
            Vec2 at = MobileParty.MainParty?.GetPosition2D ?? Vec2.Zero;

            Settlement Nearby(IFaction f)
            {
                var near = Settlement.All
                    .Where(s => s.IsTown && (f == null || s.MapFaction == f) && !s.IsUnderSiege)
                    .OrderBy(s => s.GetPosition2D.DistanceSquared(at)).Take(NearbyChoices).ToList();
                return near.Count == 0 ? null : near[MBRandom.RandomInt(near.Count)];
            }
            _offered = Nearby(o?.MapFaction is Kingdom ? o.MapFaction : null) ?? Nearby(Realm) ?? Nearby(null);
            _offeredFor = o;
            if (_offered != null) MBTextManager.SetTextVariable("SETTLEMENT", _offered.Name);
            return _offered;
        }

        internal static void SetBeloved(Hero beloved)
        {
            Save(BelovedPrefix, beloved);
            Save(HitPrefix, null);
            SetNames();
            Note("sotor_vp2_rc_obstacle");
            Journal("sotor_vp2_rc_log_wed");
            SotorLog.Info($"Royal courtship: {beloved?.Name} agreed, but is wed to {beloved?.Spouse?.Name}.");
        }

        internal static void AcceptHit()
        {
            Hero o = Obstacle;
            if (o == null) return;
            Save(HitPrefix, o);
            var r = Record;
            if (r != null)
            {
                foreach (var kv in r.CountersStartingWith(HitAtPrefix).ToList()) r.SetValue(kv.Key, 0);
                Settlement at = _offered ?? OfferSettlement();
                if (at != null) r.SetValue(HitAtPrefix + at.StringId, 1);
            }
            SetNames();
            Note("sotor_vp2_rc_hit_goal");
            Journal("sotor_vp2_rc_hit_goal");
            MarkHit();
            SotorLog.Info($"Royal courtship: the hit on {o.Name} accepted ({o.CurrentSettlement?.Name?.ToString() ?? "not in a settlement"}).");
        }

        private static Settlement _marked;

        internal static void MarkHit()
        {
            try
            {
                if (SotorBloodPath.OnPath && SotorBloodPath.Step == SotorBloodPath.PlanHeard) LogWedding();
            }
            catch { }
            try
            {
                var tracker = Campaign.Current?.VisualTrackerManager;
                if (tracker == null) return;
                Settlement want = HitTarget != null && HitTarget.IsAlive ? HitSettlement : null;
                if (_marked != null && _marked != want && tracker.CheckTracked(_marked)) tracker.RemoveTrackedObject(_marked);
                if (want != null && !tracker.CheckTracked(want)) tracker.RegisterObject(want);
                _marked = want;
            }
            catch
            {

            }
        }

        private static Hero _lastFreedBy;

        internal static void OnTargetKilled(Hero target)
        {
            Hero b = Saved(BelovedPrefix);
            if (target == null || b == null || target == _lastFreedBy) return;
            _lastFreedBy = target;
            MBTextManager.SetTextVariable("SPOUSE_NAME", target.Name);
            if (b.CharacterObject != null) Helpers.StringHelpers.SetCharacterProperties("BELOVED", b.CharacterObject);
            MBTextManager.SetTextVariable("BELOVED_NAME", b.Name);
            Note("sotor_vp2_rc_free");
            Journal("sotor_vp2_rc_log_free");
            Save(HitPrefix, null);
            MarkHit();
            SotorLog.Info($"Royal courtship: {target.Name} is dead; {b.Name} is free to marry.");
        }

        internal static bool KeptOutOfTheKeep(Hero h)
        {
            if (h == null) return false;
            if (h == King || h == Queen || h == Saved(BelovedPrefix) || h == SotorBloodPath.Bride()) return true;

            Kingdom realm = KingRoad ? RealmOf(h) : null;
            return realm != null && (h == realm.Leader || h == realm.Leader?.Spouse);
        }

        internal static bool SetNames()
        {
            try
            {
                Hero b = Saved(BelovedPrefix), s = b?.Spouse;
                if (b?.CharacterObject != null)
                {
                    Helpers.StringHelpers.SetCharacterProperties("BELOVED", b.CharacterObject);
                    MBTextManager.SetTextVariable("BELOVED_NAME", b.Name);
                }
                if (s?.CharacterObject != null)
                {
                    Helpers.StringHelpers.SetCharacterProperties("SPOUSE", s.CharacterObject);
                    MBTextManager.SetTextVariable("SPOUSE_NAME", s.Name);
                    Settlement at = HitSettlement ?? _offered;
                    MBTextManager.SetTextVariable("SETTLEMENT", at?.Name ?? s.CurrentSettlement?.Name ?? new TextObject(""));
                }
            }
            catch { }
            return true;
        }

        internal static bool SetSpouseOf(Hero h)
        {
            try
            {
                Hero s = h?.Spouse;
                if (s?.CharacterObject == null) return true;
                Helpers.StringHelpers.SetCharacterProperties("SPOUSE", s.CharacterObject);
                MBTextManager.SetTextVariable("SPOUSE_NAME", s.Name);
            }
            catch { }
            return true;
        }

        private static void Note(string id)
        {
            try { MBInformationManager.AddQuickInformation(SotorText.GetObject(id)); }
            catch { }
        }

        public const string PromisedPrefix = "bp_promised:";

        internal static Hero PromisedTo => Saved(PromisedPrefix);

        internal static bool Promised(Hero h) => h != null && PromisedTo == h;

        internal static void Promise(Hero bride)
        {
            Save(PromisedPrefix, bride);
            try
            {
                if (bride?.CharacterObject != null)
                {
                    Helpers.StringHelpers.SetCharacterProperties("BRIDE", bride.CharacterObject);
                    MBTextManager.SetTextVariable("BRIDE_NAME", bride.Name);
                }
            }
            catch { }
            Note("sotor_vp2_rc_promised");
            Journal("sotor_vp2_rc_promised");
            SotorLog.Info($"Royal courtship: the marriage with {bride?.Name} ({bride?.StringId}) is agreed by the barter; promised, the wedding waits.");
        }

        internal static bool MayFinalize(Hero talkingTo)
        {
            if (!Courting || Hero.MainHero?.Spouse != null || talkingTo?.Clan == null) return false;
            foreach (Hero h in talkingTo.Clan.AliveLords)
                if (h != null && IsRoyalTarget(h) && h.Spouse == null && Agreed(h) && !Promised(h)) return true;
            return false;
        }

        internal static Hero SetHeadOf(Hero h)
        {
            Hero head = h?.Clan?.Leader;
            try
            {
                if (head?.CharacterObject != null)
                {
                    Helpers.StringHelpers.SetCharacterProperties("HEAD", head.CharacterObject);
                    MBTextManager.SetTextVariable("HEAD_NAME", head.Name);
                }
            }
            catch { }
            return head;
        }

        public const string SentPrefix = "bp_sent:";

        internal static void Journal(string id)
        {
            try { SOTOR.Quests.SotorMythicQuest.Active(SotorPath.Vampire)?.Journal(SotorText.GetObject(id)); }
            catch (Exception ex) { SotorLog.Warn($"Royal courtship: the journal line {id} failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal static bool TermsOnCondition()
        {
            try
            {
                Hero head = Hero.OneToOneConversationHero, me = Hero.MainHero;
                if (head == null || me == null || head.Clan == null || head.Clan.Leader != head) return false;

                if (!RoyalStage || !MayFinalize(head)) return false;
                Hero bride = Hero.AllAliveHeroes.FirstOrDefault(l => l != null && l != head && l.Clan == head.Clan && l.IsLord
                    && Romance.GetRomanticLevel(me, l) == Romance.RomanceLevelEnum.CoupleAgreedOnMarriage && IsRoyalTarget(l));
                if (bride == null) return false;
                if (FactionManager.IsAtWarAgainstFaction(me.MapFaction, bride.MapFaction)) return false;
                bool nativeShows = !head.IsPrisoner && Campaign.Current.Models.MarriageModel.IsCoupleSuitableForMarriage(me, bride);
                if (nativeShows) return false;
                MBTextManager.SetTextVariable("COURTSHIP_PARTNER", bride.Name);
                if (_termsLogged != bride)
                {
                    _termsLogged = bride;
                    SotorLog.Info($"Royal courtship: {head.Name} offers the terms for {bride.Name} past native's checks "
                                  + $"(he a prisoner {head.IsPrisoner}, she in an army {bride.PartyBelongedTo?.Army != null}, in a battle {bride.PartyBelongedTo?.MapEvent != null}).");
                }
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Royal courtship: the terms' check failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }
        private static Hero _termsLogged;

        internal static void LogMarriageTerms(string why)
        {
            if (!SotorLog.DebugOn) return;
            try
            {
                Hero me = Hero.MainHero;
                if (me == null || Campaign.Current == null) return;
                var model = Campaign.Current.Models.MarriageModel;
                var offers = Campaign.Current.GetCampaignBehavior<TaleWorlds.CampaignSystem.CampaignBehaviors.IMarriageOfferCampaignBehavior>();
                string Who(Hero x) => x == null ? "none" : x.Name.ToString();
                string Fit(Hero x) => $"suitable {model.IsSuitableForMarriage(x)} (active {x.IsActive}, spouse {Who(x.Spouse)}, lord {x.IsLord}, "
                                      + $"minor faction {x.IsMinorFactionHero}, notable {x.IsNotable}, in a battle {x.PartyBelongedTo?.MapEvent != null}, "
                                      + $"in an army {x.PartyBelongedTo?.Army != null}, engaged {offers?.IsHeroEngaged(x) == true}, age {x.Age:0})";
                int n = 0;
                foreach (Hero h in Hero.AllAliveHeroes)
                {
                    if (h == null || h == me || Romance.GetRomanticLevel(me, h) != Romance.RomanceLevelEnum.CoupleAgreedOnMarriage) continue;
                    n++;
                    Hero head = h.Clan?.Leader;
                    bool inHisClan = head != null && h != head && h.Clan == head.Clan && h.IsLord;
                    bool war = FactionManager.IsAtWarAgainstFaction(me.MapFaction, h.MapFaction);
                    bool couple = model.IsCoupleSuitableForMarriage(me, h);
                    Hero c1 = Romance.GetCourtedHeroInOtherClan(me, h), c2 = Romance.GetCourtedHeroInOtherClan(h, me);
                    bool offered = inHisClan && head.IsPrisoner == false && couple && !war;
                    SotorLog.Info($"Marriage terms ({why}): {h.Name} [{h.Clan?.Name}], her head {Who(head)} (she in his clan and not him {inHisClan}, "
                                  + $"he a prisoner {head?.IsPrisoner == true}); couple suitable {couple} (clans fit {model.IsClanSuitableForMarriage(me.Clan)}/"
                                  + $"{model.IsClanSuitableForMarriage(h.Clan)}, both clan leaders {me.Clan?.Leader == me && h.Clan?.Leader == h}, same sex "
                                  + $"{me.IsFemale == h.IsFemale}, courting another of the clan {Who(c1)}/{Who(c2)}); at war {war} ({me.MapFaction?.Name} vs "
                                  + $"{h.MapFaction?.Name}); you: {Fit(me)}; she: {Fit(h)}; => terms offered by {Who(head)}: {offered}.");
                }
                if (n == 0) SotorLog.Info($"Marriage terms ({why}): nobody is at 'agreed to marry' with you.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Marriage terms: the check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void SentToHead(Hero bride)
        {
            if (bride == null || Saved(SentPrefix) == bride) return;
            Save(SentPrefix, bride);
            SetBrideNames(bride);
            Hero head = SetHeadOf(bride);
            Journal(head == null || head == bride ? "sotor_vp2_rc_log_head_self" : "sotor_vp2_rc_log_head");
            SotorLog.Info($"Royal courtship: {bride.Name} sends you to {(head == null || head == bride ? "herself, leading her clan" : head.Name.ToString())} for the terms.");
            LogMarriageTerms("sent to the head");
        }

        public const string KHostLogged = "bp_wedding_host_logged";

        public const string KBrideAgreed = "bp_bride_agreed";

        internal static void LogWedding()
        {
            if (SotorBloodPath.Flag(KHostLogged)) return;
            Kingdom realm = SOTOR.AbilitySystem.Missions.SotorRedWedding.PickRealm();
            if (realm == null) return;
            SotorBloodPath.SetFlag(KHostLogged);
            MBTextManager.SetTextVariable("KINGDOM", realm.Name);
            Journal(realm.Settlements.Any(s => s != null && s.IsTown) ? "sotor_vp2_rw_goal_host" : "sotor_vp2_rw_goal_host_castle");
        }

        internal static void CheckWeddingStage()
        {
            try
            {
                if (!SotorBloodPath.OnPath) return;
                int step = SotorBloodPath.Step;

                if (step < SotorBloodPath.BrideTurned && !SotorBloodPath.Flag(KBrideAgreed) || step >= SotorBloodPath.WeddingDone) return;
                Kingdom realm = Realm;
                Hero recorded = SotorBloodPath.BrideRecorded();
                string why;
                if (realm != null && realm.RulingClan == Clan.PlayerClan)
                {

                    if (!SotorBloodPath.Flag(KKingRoad)) return;
                    why = recorded == null || !recorded.IsAlive || RealmOf(recorded) == null ? "sotor_vp2_rc_log_lost_king" : null;
                    realm = RealmOf(recorded);
                }
                else
                {
                    bool vassal = realm != null && !Clan.PlayerClan.IsUnderMercenaryService && realm.Settlements.Count > 0;
                    why = !vassal ? "sotor_vp2_rc_log_lost_realm"
                        : recorded == null || !recorded.IsAlive ? "sotor_vp2_rc_log_lost_dead"
                        : !IsRoyalBlood(recorded) ? "sotor_vp2_rc_log_lost_blood"
                        : null;
                }
                if (why == null) return;
                SetBrideNames(recorded);
                if (realm != null) MBTextManager.SetTextVariable("KINGDOM", realm.Name);
                SotorLog.Info($"Royal courtship: the wedding cannot be held ({why}, bride {recorded?.Name?.ToString() ?? "none"}, realm {realm?.Name?.ToString() ?? "none"}); back to the royal orders.");
                ClearCourtship();
                SotorBloodPath.ClearBride();
                SotorBloodPath.SetFlag(KHostLogged, false);
                SotorBloodPath.SetFlag(KBrideAgreed, false);
                SotorBloodPath.RegressTo(SotorBloodPath.RoyalOrders);
                Journal(why);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Royal courtship: the wedding's check failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void ClearCrownVote(Kingdom realm)
        {
            try
            {
                if (realm == null || realm.RulingClan != Clan.PlayerClan) return;
                var votes = realm.UnresolvedDecisions
                    .Where(d => d is TaleWorlds.CampaignSystem.Election.KingSelectionKingdomDecision).ToList();
                foreach (var d in votes) realm.RemoveDecision(d);
                if (votes.Count > 0) SotorLog.Info($"Royal courtship: {votes.Count} vote(s) for a new king of {realm.Name} called off; the crown is yours.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Royal courtship: the vote for a new king could not be called off ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void ClearCrownVoteHourly()
        {
            if (!SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone)) return;
            ClearCrownVote(Clan.PlayerClan?.Kingdom);
        }

        internal static void ClearCourtship()
        {
            Save(BelovedPrefix, null);
            Save(HitPrefix, null);
            Save(PromisedPrefix, null);
            Save(SentPrefix, null);
            var r = Record;
            if (r != null) foreach (var kv in r.CountersStartingWith(HitAtPrefix).ToList()) r.SetValue(kv.Key, 0);
            _offered = null;
            _offeredFor = null;
            _lastFreedBy = null;
            MarkHit();
        }

        internal static void OnHeroKilled(Hero victim)
        {
            if (victim == null || !Courting) return;
            Hero b = Saved(BelovedPrefix);
            if (b == null || !b.IsAlive) return;
            bool hers = Saved(HitPrefix) == victim || (b.Spouse == null && b.ExSpouses != null && b.ExSpouses.Contains(victim));
            if (hers) OnTargetKilled(victim);
        }

        private static readonly System.Collections.Generic.HashSet<string> _absorbing = new System.Collections.Generic.HashSet<string>();

        internal static bool IsAbsorbing(Kingdom realm) => realm != null && _absorbing.Contains(realm.StringId);

        internal static void DoneAbsorbing(Kingdom realm)
        {
            if (realm != null) _absorbing.Remove(realm.StringId);
        }

        internal static bool AbsorbRealm(Kingdom realm, Kingdom mine)
        {
            if (realm == null || mine == null || realm == mine || realm.IsEliminated) return false;
            _absorbing.Add(realm.StringId);
            try
            {
                foreach (var d in realm.UnresolvedDecisions.ToList()) realm.RemoveDecision(d);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"King's road: {realm.Name}'s open votes could not be withdrawn ({ex.GetType().Name}): {ex.Message}");
            }
            int moved = MoveAllClans(realm, mine);
            int left = realm.Clans.Count(c => c != null && !c.IsEliminated);
            SotorBloodKissBehavior.Current?.QueueKingdomEnd(realm);
            SotorLog.Info($"King's road: {realm.Name} absorbed into {mine.Name}: {moved} clan(s) moved, {left} left in it; the realm ends on the map.");
            return left == 0;
        }

        internal static int MoveAllClans(Kingdom realm, Kingdom mine)
        {
            if (realm == null || mine == null || realm == mine) return 0;
            int moved = 0;
            Clan ruling = realm.RulingClan;
            var clans = realm.Clans.Where(c => c != null && !c.IsEliminated && c != Clan.PlayerClan)
                .OrderBy(c => c == ruling ? 1 : 0).ToList();
            foreach (Clan c in clans)
            {
                try
                {
                    if (c.Kingdom != realm) continue;
                    if (c.IsUnderMercenaryService) ChangeKingdomAction.ApplyByLeaveKingdomAsMercenary(c, false);
                    else ChangeKingdomAction.ApplyByJoinToKingdom(c, mine, default(CampaignTime), false);
                    moved++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"King's road: {c.Name} could not leave {realm.Name} ({ex.GetType().Name}): {ex.Message}");
                }
            }
            return moved;
        }

        internal static bool SetBrideNames(Hero h)
        {
            try
            {
                if (h?.CharacterObject == null) return true;
                Helpers.StringHelpers.SetCharacterProperties("BRIDE", h.CharacterObject);
                MBTextManager.SetTextVariable("BRIDE_NAME", h.Name);
            }
            catch { }
            return true;
        }
    }
}
