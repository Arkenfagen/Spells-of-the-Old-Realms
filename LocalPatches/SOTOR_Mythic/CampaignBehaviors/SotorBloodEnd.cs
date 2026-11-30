using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.Core;
using TaleWorlds.CampaignSystem.CharacterDevelopment;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodEnd
    {
        public static bool MassacreOpen =>
            SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone) && SotorBloodPath.Before(SotorBloodPath.MassacreDone)
            && SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismElder;

        public static bool CountessNightOpen =>
            SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone) && SotorBloodPath.Before(SotorBloodPath.ElderFaced)
            && SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismCountess;

        internal static void Choose(int schism)
        {
            SotorBloodPath.Set(SotorBloodPath.KSchism, schism);
            if (schism == SotorBloodPath.SchismCountess) RowanStaysWithTheElder();

            if (schism == SotorBloodPath.SchismElder)
            {
                var line = SotorText.GetObject("sotor_vp2_log_way_elder");
                line.SetTextVariable("TOWN_NAME", SotorTownMassacre.TownName());
                SotorBloodPathFlow.Notice("sotor_vp2_log_way_elder", line);
            }
            SotorLog.Info($"Path of Blood: the falling out: {(schism == SotorBloodPath.SchismElder ? "the Elder's way (the massacre)" : "the Countess's way (the night in the keep)")}.");
        }

        internal static void RowanStaysWithTheElder()
        {
            Hero rowan = SotorBloodKeep.RowanHero;
            if (rowan == null || !rowan.IsAlive) return;
            try
            {
                bool wasOurs = rowan.CompanionOf != null || rowan.Clan == Clan.PlayerClan;
                if (rowan.CompanionOf != null)
                {
                    try { TaleWorlds.CampaignSystem.Actions.RemoveCompanionAction.ApplyAfterQuest(rowan.CompanionOf, rowan); }
                    catch (Exception ex) { SotorLog.Warn($"Path of Blood: Rowan could not leave your clan ({ex.GetType().Name}): {ex.Message}"); }
                }
                var roster = MobileParty.MainParty?.MemberRoster;
                if (roster != null && roster.Contains(rowan.CharacterObject)) roster.AddToCounts(rowan.CharacterObject, -1);
                if (rowan.HeroState != Hero.CharacterStates.Disabled) rowan.ChangeState(Hero.CharacterStates.Disabled);
                SotorLog.Info($"Path of Blood: Rowan stays with the Elder (out of your party{(wasOurs ? " and your clan" : "")}; clan now {rowan.Clan?.Name?.ToString() ?? "none"}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: Rowan could not stay behind ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string KHalderEnd = "bp_halder_end";

        internal static void TakeHalder(string why) => TakeCompanion(SotorMentorHeroes.Halder(false), why);

        internal static string BoundKey(string id) => "bp_bound_" + id;
        internal static bool WasBound(Hero h) => h != null && SotorBloodPath.Flag(BoundKey(h.StringId));

        internal static void TakeCompanion(Hero h, string why)
        {
            if (h == null || !h.IsAlive) return;
            try { SotorBloodPath.SetFlag(BoundKey(h.StringId)); } catch { }
            try
            {
                bool templated = h.CharacterObject?.OriginalCharacter != null;

                if (h.CompanionOf == Clan.PlayerClan || IsYours(h))
                {
                    if (!templated) AsClanLord(h);
                    if (h.IsActive && !h.IsPrisoner && h.PartyBelongedTo == null && h.GovernorOf == null && MobileParty.MainParty != null)
                        TaleWorlds.CampaignSystem.Actions.AddHeroToPartyAction.Apply(h, MobileParty.MainParty, true);
                    SotorMentorHeroes.WhenYours(h);
                    SotorLog.Info($"Path of Blood: {h.Name} is already yours ({why}).");
                    return;
                }
                h.HiddenInEncyclopedia = false;
                if (h.CharacterObject != null) h.CharacterObject.HiddenInEncyclopedia = false;
                h.SetHasMet();
                h.ChangeState(Hero.CharacterStates.Active);
                if (templated)
                {
                    if (h.Occupation != Occupation.Wanderer) h.SetNewOccupation(Occupation.Wanderer);
                    TaleWorlds.CampaignSystem.Actions.AddCompanionAction.Apply(Clan.PlayerClan, h);
                }
                else AsClanLord(h);
                TaleWorlds.CampaignSystem.Actions.AddHeroToPartyAction.Apply(h, MobileParty.MainParty, true);
                SotorMentorHeroes.WhenYours(h);
                SotorLog.Info($"Path of Blood: {h.Name} joins you ({why}) as {(templated ? "a companion" : "a lord of your clan")}; in your party: {h.PartyBelongedTo == MobileParty.MainParty}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: {h.Name} could not join ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void AsClanLord(Hero h)
        {
            if (h.CompanionOf != null) h.CompanionOf = null;
            if (h.Occupation != Occupation.Lord) h.SetNewOccupation(Occupation.Lord);
            if (h.Clan != Clan.PlayerClan) h.Clan = Clan.PlayerClan;
        }

        internal static void KeepPuppets()
        {
            if (!SotorBloodPath.OnPath || !SotorBloodPath.AtLeast(SotorBloodPath.Ascended)) return;
            try
            {
                if (SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 2) Adopt(SotorMentorDialogs.VampireId);
                if (SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 3) Adopt(SotorMentorHeroes.CountessId);

                Hero halder = Campaign.Current?.CampaignObjectManager?.Find<Hero>(SotorMentorHeroes.HalderId);
                if (halder != null && halder.IsAlive && IsYours(halder)) TakeCompanion(halder, "yours from an older save (made safe)");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the puppets' check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Adopt(string id)
        {
            Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(id);
            if (h == null || !h.IsAlive) return;

            if (IsYours(h)) { TakeCompanion(h, "yours from an older save (made safe)"); return; }

            if (WasBound(h)) return;

            if (h.Clan != null && h.Clan.Leader == h) { SotorLog.Info($"Path of Blood: {h.Name} leads {h.Clan.Name}; not taken as a puppet."); return; }
            TakeCompanion(SotorMentorHeroes.CountessId == id ? SotorMentorHeroes.Countess(false) : SotorMentorHeroes.Elder(false), "a puppet from an older save");
        }

        internal static bool IsYours(Hero h) => h != null && h.Clan != null && h.Clan == Clan.PlayerClan;

        public const string KAgainstElder = "bp_against_elder";

        public const string KHeardKnight = "bp_heard_knight";

        public const string KSpouseRemoved = "bp_spouse_removed";

        public const string KBriefed = "bp_briefed";

        internal static void Briefed()
        {
            SotorBloodPath.SetFlag(KBriefed);
            try { SotorBloodKeep.B?.TrackKeepNow(); } catch { }
            SotorBloodPathFlow.Notice("sotor_vp2_ts_briefed");
            SotorLog.Info("Path of Blood: outside the city: the Countess's plan heard; the Blood Keep marked (after dark: over the rooftops).");

            if (AbilitySystem.Missions.SotorPrisonBreak.Needed) AbilitySystem.Missions.SotorPrisonBreak.HoldTheSpouse();

            if (AbilitySystem.Missions.SotorPrisonBreak.Needed && !AbilitySystem.Missions.SotorPrisonBreak.UseOld
                && TaleWorlds.MountAndBlade.Mission.Current == null)
                GoToThePrison();
        }

        internal static void GoToThePrison()
        {
            if (AbilitySystem.Missions.SotorPrisonBreak.Needed)
                SotorBloodEndFlow.OpenAfterThisMission(() => AbilitySystem.Missions.SotorPrisonBreak.Open(), "the prison break");
        }

        public const string KSeatSacked = "bp_seat_sacked";
        private const int SackHost = 1000;
        private const float SackLoyalty = 40f;

        internal static void DevastateSeat(string why)
        {
            try
            {
                if (SotorBloodPath.Flag(KSeatSacked)) return;
                Settlement seat = SotorTownMassacre.Seat();
                if (seat?.Town == null) { SotorLog.Warn($"Path of Blood: no seat recorded; nothing devastated ({why})."); return; }
                SotorBloodPath.SetFlag(KSeatSacked);
                Town town = seat.Town;
                float prosperity = town.Prosperity;
                float lost = 1.5f * (TaleWorlds.Library.MathF.Log(SackHost * 0.04f + 2f, 2f) * 2.5f + 2.5f) * 0.01f * prosperity;
                town.Prosperity = Math.Max(0f, prosperity - lost);
                int levels = TaleWorlds.Library.MathF.Ceiling(1.5f * TaleWorlds.Library.MathF.Floor(TaleWorlds.Library.MathF.Log(SackHost * 0.02f + 2f, 2f)));
                int down = 0;
                for (int i = 0; i < levels; i++)
                {
                    Building b = town.Buildings?.Where(x => x != null && !x.BuildingType.IsDailyProject && x.CurrentLevel > 0).GetRandomElementInefficiently();
                    if (b == null) break;
                    b.LevelDown();
                    down++;
                }
                town.Loyalty = Math.Max(0f, town.Loyalty - SackLoyalty);
                int notables = 0;
                foreach (Hero n in seat.Notables.ToList()) { n.AddPower(n.Power * -0.5f); notables++; }
                SotorLog.Info($"Path of Blood: {seat.Name} devastated ({why}): prosperity {prosperity:0} -> {town.Prosperity:0}, {down} building level(s) lost, "
                              + $"loyalty {town.Loyalty:0}, {notables} notable(s) at half power.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the seat's devastation failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void RetryOutsideTalk()
        {
            if (!CountessNightOpen || SotorBloodPath.Flag(KBriefed) || SotorBloodEndFlow.Pending) return;

            if (AbilitySystem.Missions.SotorPrisonBreak.Needed) return;
            if (TaleWorlds.MountAndBlade.Mission.Current != null || MobileParty.MainParty?.MapEvent != null) return;

            if (Hero.MainHero == null || Hero.MainHero.IsPrisoner || TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.Current != null) return;
            SotorBloodEndFlow.OpenAfterThisMission(OpenCountessTalk, "the Countess's talk outside the city (again)");
        }

        internal static void OpenCountessTalk()
        {
            Hero c = SotorMentorHeroes.Countess();
            if (c?.CharacterObject == null) { SotorLog.Warn("Path of Blood: no Countess for the talk outside the city."); return; }
            CampaignMapConversation.OpenConversation(
                new ConversationCharacterData(CharacterObject.PlayerCharacter, PartyBase.MainParty),
                new ConversationCharacterData(c.CharacterObject, null, true, true));
        }

        public static bool ReturnsOpen =>
            SotorBloodPath.AtLeast(SotorBloodPath.MassacreDone) && SotorBloodPath.Before(SotorBloodPath.CountessReturned)
            && SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismElder;

        public static bool ChallengeOpen =>
            Fixed() && SotorBloodPath.OnPath && SotorBloodPath.Before(SotorBloodPath.Ascended)
            && SotorBloodPath.AtLeast(SotorBloodPath.CountessReturned) && SotorBloodPath.Before(SotorBloodPath.ElderFaced)
            && SotorBloodPath.InWitchingHour;

        private static bool Fixed() { SotorBloodPath.FixOldWitchingWait(); return true; }

        public static bool BeforeTheChallenge =>
            Fixed() && SotorBloodPath.OnPath && SotorBloodPath.Step == SotorBloodPath.CountessReturned && !SotorBloodPath.InWitchingHour;

        public const string KWitchingNoticed = "be_dusk_noticed";

        internal static void StoryDeaths()
        {
            if (!SotorBloodPath.OnPath || TaleWorlds.MountAndBlade.Mission.Current != null) return;
            if (SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 1) MarkDead(SotorMentorDialogs.VampireId, "the Elder slain");
            if (SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 2) MarkDead(SotorMentorHeroes.CountessId, "the Countess killed");
            FallenSets();
        }

        public const string KGearCountess = "bp_gear_countess", KGearHalder = "bp_gear_halder";

        private static void FallenSets()
        {
            try
            {
                if (!SotorBloodPath.Flag(KGearCountess) && SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 2)
                {
                    SotorBloodPath.SetFlag(KGearCountess);
                    GiveArmor(SotorMentorHeroes.CountessId, "the Countess");
                }
                Hero halder = Campaign.Current?.CampaignObjectManager?.Find<Hero>(SotorMentorHeroes.HalderId);
                if (!SotorBloodPath.Flag(KGearHalder) && (SotorBloodPath.Get(KHalderEnd) == 1 || (halder != null && !halder.IsAlive)))
                {
                    SotorBloodPath.SetFlag(KGearHalder);
                    GiveArmor(SotorMentorHeroes.HalderId, "Anselm Halder");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the fallen's sets failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void GiveArmor(string id, string who)
        {
            Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(id);
            Equipment eq = h?.BattleEquipment ?? TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(id)?.FirstBattleEquipment;
            var roster = MobileParty.MainParty?.ItemRoster;
            if (eq == null || roster == null) return;
            int n = 0;
            for (EquipmentIndex i = EquipmentIndex.ArmorItemBeginSlot; i < EquipmentIndex.ArmorItemEndSlot; i++)
            {
                EquipmentElement el = eq[i];
                if (el.IsEmpty || el.Item == null) continue;
                roster.AddToCounts(el, 1);
                n++;
            }
            SotorLog.Info($"Path of Blood: {who}'s armor, {n} piece(s), into your baggage.");
        }

        private static void MarkDead(string id, string why)
        {
            Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(id);
            if (h == null || !h.IsAlive || IsYours(h)) return;
            try
            {
                SotorMentorHeroes.StoryDeathOf = id;
                if (h.HeroState == Hero.CharacterStates.Disabled) h.ChangeState(Hero.CharacterStates.Active);
                TaleWorlds.CampaignSystem.Actions.KillCharacterAction.ApplyByMurder(h, null, false);
                SotorLog.Info($"Path of Blood: {why}; {h.Name}'s hero is {(h.IsAlive ? "STILL ALIVE (a mod kept him)" : "dead")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: {why}, but the hero could not be marked dead ({ex.GetType().Name}): {ex.Message}");
            }
            finally
            {
                SotorMentorHeroes.StoryDeathOf = null;
            }
        }

        internal static void WitchingHourNotice()
        {

            if (!ChallengeOpen || SotorBloodPath.Flag(KWitchingNoticed)) return;
            SotorBloodPath.SetFlag(KWitchingNoticed);
            SotorLog.Info("Path of Blood: the witching hour (night); the Elder's challenge is open.");
        }

        public const string KReckoned = "bp_reckoned";
        public const string KExiled = "bp_exiled";

        public static bool CountessGone =>
            SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 2 || SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 3
            || (SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismElder && SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone))
            || IsYours(Campaign.Current?.CampaignObjectManager?.Find<Hero>(SotorMentorHeroes.CountessId));

        public static bool ElderGone =>
            SotorBloodPath.AtLeast(SotorBloodPath.ElderFaced) && (SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 1 || SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 2);

        private static int _lastMarryLogDay = -1;

        internal static void MarryTheBride()
        {
            if (!SotorBloodPath.OnPath || !SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone)) return;
            if (TaleWorlds.MountAndBlade.Mission.Current != null) return;
            Hero me = Hero.MainHero, bride = SotorBloodPath.Bride();

            if (me != null && bride != null && bride.IsAlive && me.Spouse == bride) { SotorBloodPath.SetFlag(KWedOnce); KeepTheBond(me, bride); return; }

            if (SotorBloodPath.Flag(KWedOnce)) return;
            if (me == null || bride == null || !bride.IsAlive || bride.Clan != Clan.PlayerClan || me.Spouse != null || bride.Spouse != null) return;
            if (Wed(me, bride, "on the map")) return;
            int day = (int)CampaignTime.Now.ToDays;
            if (day == _lastMarryLogDay) return;
            _lastMarryLogDay = day;
            SotorLog.Warn($"Path of Blood: {bride.Name} is in your clan but still not your spouse: {WhyNoMarriage(me, bride)}.");
        }

        internal static bool Wed(Hero me, Hero bride, string where)
        {
            SotorQuietMarriagePatch.Quiet = TaleWorlds.MountAndBlade.Mission.Current != null;
            try
            {
                bool wed = WedNow(me, bride, where);
                if (wed) { SotorBloodPath.SetFlag(KWedOnce); BondTheCouple(me, bride, where); }
                return wed;
            }
            finally { SotorQuietMarriagePatch.Quiet = false; }
        }

        private const int BondFloor = 50;
        private const string KBonded = "bp_bride_bonded", KWedOnce = "bp_bride_wed_once";

        internal static void BondTheCouple(Hero me, Hero bride, string where)
        {
            try
            {
                if (me == null || bride == null) return;
                CharacterRelationManager.SetHeroRelation(me, bride, 100);
                bool drama = (DramalordLove(me, bride, 100, true) | DramalordLove(bride, me, 100, true)) != 0;
                SotorBloodPath.SetFlag(KBonded);
                SotorLog.Info($"Path of Blood: {me.Name} and {bride.Name}'s bond set ({where}): relation 100{(drama ? ", Dramalord love 100 both ways" : ", no Dramalord")}.");
            }
            catch (Exception ex) { SotorLog.Warn($"Path of Blood: the couple's bond could not be set ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static void KeepTheBond(Hero me, Hero bride)
        {
            if (!SotorBloodPath.Flag(KBonded)) { BondTheCouple(me, bride, "a save wed before the bond"); return; }
            try
            {
                bool low = DramalordLove(me, bride, 0, false) < BondFloor || DramalordLove(bride, me, 0, false) < BondFloor;
                if (!low) return;
                DramalordLove(me, bride, 100, true);
                DramalordLove(bride, me, 100, true);
                SotorLog.Info($"Path of Blood: Dramalord's love between {me.Name} and {bride.Name} fell under {BondFloor}; back to 100.");
            }
            catch { }
        }

        private static System.Reflection.MethodInfo _dramaGetRelation;
        private static bool _dramaLooked;

        private static int DramalordLove(Hero a, Hero b, int value, bool set)
        {
            if (!_dramaLooked)
            {
                _dramaLooked = true;
                try
                {
                    Type ext = HarmonyLib.AccessTools.TypeByName("Dramalord.Extensions.HeroExtensions");
                    _dramaGetRelation = ext?.GetMethod("GetRelationTo", new[] { typeof(Hero), typeof(Hero) });
                }
                catch { _dramaGetRelation = null; }
            }
            if (_dramaGetRelation == null || a == null || b == null) return set ? 0 : int.MaxValue;
            object rel = _dramaGetRelation.Invoke(null, new object[] { a, b });
            if (rel == null) return set ? 0 : int.MaxValue;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var love = rel.GetType().GetProperty("Love", flags);
            if (set)
            {
                love?.SetValue(rel, value);
                rel.GetType().GetProperty("LastInteraction", flags)?.SetValue(rel, CampaignTime.Now);
                return 1;
            }
            return love != null ? (int)love.GetValue(rel) : int.MaxValue;
        }

        private static bool WedNow(Hero me, Hero bride, string where)
        {
            if (me == null || bride == null || !bride.IsAlive) return false;
            if (me.Spouse == bride) return true;
            if (me.Spouse != null || bride.Spouse != null) return false;
            try
            {
                EndCourtships(me);
                EndCourtships(bride);
                if (bride.Clan != me.Clan)
                {
                    try { TaleWorlds.CampaignSystem.Actions.MarriageAction.Apply(me, bride, false); }
                    catch (Exception ex) { SotorLog.Warn($"Path of Blood: native's marriage threw ({ex.GetType().Name}): {ex.Message}"); }
                    if (me.Spouse == bride)
                    {
                        SotorLog.Info($"Path of Blood: {me.Name} and {bride.Name} are wed ({where}; native's marriage, she is of {bride.Clan?.Name} now).");
                        return true;
                    }
                    SotorLog.Warn($"Path of Blood: native refused the marriage ({where}): {WhyNoMarriage(me, bride)}; she joins your clan and you are wed by its steps.");
                    try { SotorBloodKissBehavior.Current?.BrideJoinsYou(bride); } catch { }
                    if (bride.Clan != me.Clan) return false;
                }

                me.Spouse = bride;
                bride.Spouse = me;
                try
                {
                    var model = Campaign.Current.Models.MarriageModel;
                    TaleWorlds.CampaignSystem.Actions.ChangeRelationAction.ApplyRelationChangeBetweenHeroes(me, bride, model.GetEffectiveRelationIncrease(me, bride), false);
                }
                catch { }
                try
                {
                    var dispatch = HarmonyLib.AccessTools.Method(typeof(CampaignEventDispatcher), "OnBeforeHeroesMarried");
                    dispatch?.Invoke(CampaignEventDispatcher.Instance, new object[] { me, bride, false });
                }
                catch (Exception ex) { SotorLog.Warn($"Path of Blood: the marriage's event failed ({ex.GetType().Name}): {ex.Message}"); }
                EndCourtships(me);
                EndCourtships(bride);
                try { TaleWorlds.CampaignSystem.Actions.ChangeRomanticStateAction.Apply(me, bride, Romance.RomanceLevelEnum.Marriage); } catch { }
                SotorLog.Info($"Path of Blood: {me.Name} and {bride.Name} are wed ({where}; one clan, {me.Clan?.Name}: native's marriage steps without RoT's clan-pair check).");
                return me.Spouse == bride;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the wedding failed ({where}) ({ex.GetType().Name}): {ex.Message}");
                return me.Spouse == bride;
            }
        }

        private static void EndCourtships(Hero h)
        {
            try { HarmonyLib.AccessTools.Method(typeof(Romance), "EndAllCourtships")?.Invoke(null, new object[] { h }); } catch { }
        }

        internal static string WhyNoMarriage(Hero a, Hero b)
        {
            var why = new List<string>();
            try
            {
                var model = Campaign.Current.Models.MarriageModel;
                if (!model.IsClanSuitableForMarriage(a.Clan)) why.Add($"{a.Name}'s clan unsuitable");
                if (!model.IsClanSuitableForMarriage(b.Clan)) why.Add($"{b.Name}'s clan unsuitable");
                if (a.Clan?.Leader == a && b.Clan?.Leader == b) why.Add("both lead a clan");
                if (a.IsFemale == b.IsFemale) why.Add("same sex");
                foreach (Hero h in new[] { a, b })
                {
                    if (!h.IsActive) why.Add($"{h.Name} not active ({h.HeroState})");
                    if (h.Spouse != null) why.Add($"{h.Name} wed to {h.Spouse.Name}");
                    if (!h.IsLord) why.Add($"{h.Name} not a lord ({h.Occupation})");
                    if (h.IsMinorFactionHero) why.Add($"{h.Name} a minor faction's");
                    if (h.PartyBelongedTo?.MapEvent != null) why.Add($"{h.Name}'s party in a battle");
                    if (h.PartyBelongedTo?.Army != null) why.Add($"{h.Name}'s party in an army ({h.PartyBelongedTo.Army.Name})");
                    var offers = Campaign.Current.GetCampaignBehavior<TaleWorlds.CampaignSystem.CampaignBehaviors.IMarriageOfferCampaignBehavior>();
                    if (offers != null && offers.IsHeroEngaged(h)) why.Add($"{h.Name} engaged (a marriage offer pending)");
                    if (model.IsSuitableForMarriage(h) && !h.CanMarry()) why.Add($"another mod vetoes {h.Name} (CanHeroMarry)");
                }
                if (why.Count == 0) why.Add("related, or courting someone else in the other's clan (native's Romance)");
            }
            catch (Exception ex) { why.Add($"the check failed ({ex.GetType().Name})"); }
            return string.Join("; ", why);
        }

        public const string KLastSparOffered = "bp_last_spar_offered";

        internal static void Ascend(int elderEnd, TaleWorlds.MountAndBlade.Agent elderAgent)
        {
            if (SotorBloodPath.AtLeast(SotorBloodPath.Ascended)) return;
            SotorBloodPath.SetStep(SotorBloodPath.Ascended);
            SotorBloodPath.SetFlag(SotorBloodPath.KGrandMaster);
            int gear = 0;
            try
            {

                CharacterObject elder = elderEnd == 1 ? SotorMentorHeroes.Elder(false)?.CharacterObject ?? SotorMentorDialogs.Vampire : null;
                Equipment war = elder?.FirstBattleEquipment;
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; war != null && i < EquipmentIndex.NumEquipmentSetSlots; i++)
                {
                    EquipmentElement el = war[i];
                    if (el.IsEmpty || el.Item == null) continue;
                    MobileParty.MainParty?.ItemRoster?.AddToCounts(el, 1);
                    gear++;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the Elder's war gear could not be given ({ex.GetType().Name}): {ex.Message}");
            }
            try { SOTOR.Quests.SotorMythicQuest.Active(SotorPath.Vampire)?.EndAscended(SotorText.GetObject("sotor_vp2_asc_done")); } catch (Exception ex) { SotorLog.Warn($"Path of Blood: the quest could not end ({ex.GetType().Name}): {ex.Message}"); }
            SotorLog.Info($"Path of Blood: the ascension (the Elder {(elderEnd == 1 ? "slain" : elderEnd == 2 ? "the Countess's puppet" : "serving")}): "
                          + $"{gear} piece(s) of his war gear in your baggage, Grand Master.");
        }

        internal static void OpenTheWay()
        {
            int schism = SotorBloodPath.Get(SotorBloodPath.KSchism);
            if (schism == SotorBloodPath.SchismElder) SotorBloodEndFlow.OpenAfterThisMission(() => SotorTownMassacre.Open(), "the massacre");
            else if (schism == SotorBloodPath.SchismCountess)
            {

                if (AbilitySystem.Missions.SotorPrisonBreak.Needed)
                {
                    AbilitySystem.Missions.SotorPrisonBreak.HoldTheSpouse();
                    SotorBloodEndFlow.OpenAfterThisMission(() => AbilitySystem.Missions.SotorPrisonBreak.Open(), "the prison break (her plan at its door)");
                }
                else
                {
                    DevastateSeat("the Elder's massacre, on the Countess's way");
                    SotorBloodEndFlow.OpenAfterThisMission(OpenCountessTalk, "the Countess's talk outside the city");
                }
            }
        }
    }

    public static class SotorBloodEndConsole
    {
        [TaleWorlds.Library.CommandLineFunctionality.CommandLineArgumentFunction("blood_end", "sotor")]
        public static string Run(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (SotorMythicPathBehavior.Current == null) return "Load a campaign first.";
            string cmd = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            switch (cmd)
            {
                case "wedding":
                    SotorRedWedding.Open(SotorRedWedding.Seat);
                    return "The Red Wedding.";
                case "massacre":
                    SotorTownMassacre.Open();
                    return "The town's massacre (the Elder's way).";
                case "stealth":
                    SotorTownStealth.Open();
                    return "The town by stealth (the Countess's way).";
                case "night":
                    SotorCountessNight.Open();
                    return "The night in the keep: Rowan in the courtyard, the Elder in the throne room.";
                case "challenge":
                    SotorCountessNight.Open(SotorCountessNight.Mode.Challenge);
                    return "The Elder's challenge in the throne room.";
                case "reckoning":

                    SotorBloodPath.Set(SotorBloodPath.KStep, SotorBloodPath.Furnished);
                    foreach (string k in new[] { SotorBloodEnd.KReckoned, SotorBloodEnd.KExiled, SotorBloodEnd.KAgainstElder, SotorCountessNight.KCountessEnd, SotorBloodPath.KSchism })
                        SotorBloodPath.Set(k, 0);
                    SotorBloodKeepMission.Open(SotorBloodKeepMission.Visit.Walk);
                    return "The reckoning: talk to the Elder in the hall (as a king: her exile and her fight).";
                case "returns":
                    SotorCountessReturns.Open();
                    return "Retaking the keep from the Countess (the Elder's way): her dead on the way up, she before the throne.";
                case "prison":
                {

                    string mapId = null;
                    bool skip = false;

                    SotorPrisonBreak.UseOld = false;
                    SotorNativePrisonBreak.Extras = true;
                    for (int i = 1; i < args.Count; i++)
                    {
                        string word = args[i] ?? "";
                        if (word.Equals("maps", StringComparison.OrdinalIgnoreCase) || word.Equals("map", StringComparison.OrdinalIgnoreCase))
                            return SotorPrisonBreak.MapsLine();
                        if (word.Equals("old", StringComparison.OrdinalIgnoreCase)) { SotorPrisonBreak.UseOld = true; continue; }
                        if (word.Equals("plain", StringComparison.OrdinalIgnoreCase) || word.Equals("native", StringComparison.OrdinalIgnoreCase))
                        { SotorNativePrisonBreak.Extras = false; continue; }
                        PrisonMap pm = PrisonMap.Find(word);
                        if (pm != null) mapId = pm.Id;
                        else if (word.StartsWith("s", StringComparison.OrdinalIgnoreCase)) skip = true;
                        else return $"No prison map \"{word}\". " + SotorPrisonBreak.MapsLine();
                    }
                    if (!SotorBloodPath.OnPath) return "Not on the Path of Blood (sotor.mythic_begin vampire, then sotor.mythic_accept, or drink Dragon Blood first).";
                    Hero spouse = SotorPrisonBreak.Spouse;
                    if (spouse == null || !spouse.IsAlive) return "No spouse or bride to rescue: marry someone, or run the wedding once.";
                    if (SotorBloodPath.Step < SotorBloodPath.WeddingDone) SotorBloodPath.Set(SotorBloodPath.KStep, SotorBloodPath.WeddingDone);
                    if (SotorBloodPath.Step >= SotorBloodPath.ElderFaced) SotorBloodPath.Set(SotorBloodPath.KStep, SotorBloodPath.WeddingDone);
                    if (SotorBloodPath.Get(SotorBloodPath.KSchism) != SotorBloodPath.SchismCountess) SotorBloodEnd.Choose(SotorBloodPath.SchismCountess);
                    else SotorBloodEnd.RowanStaysWithTheElder();
                    SotorBloodPath.SetFlag(SotorPrisonBreak.KBrideFreed, false);

                    SotorBloodPath.SetFlag(SotorBloodEnd.KSeatSacked, false);
                    if (SotorTownMassacre.Seat() == null)
                    {
                        Settlement near = null;
                        try { near = Helpers.SettlementHelper.FindNearestSettlementToMobileParty(MobileParty.MainParty, MobileParty.NavigationType.Default, x => x.IsTown); } catch { }
                        int at = near != null ? Settlement.All.IndexOf(near) : -1;
                        if (at >= 0) SotorBloodPath.Set(SotorBloodPath.KWeddingSeat, at + 1);
                    }
                    SotorBloodPath.SetFlag(SotorBloodEnd.KBriefed, skip);
                    SotorPrisonBreak.HoldTheSpouse();
                    string opened = mapId ?? SotorPrisonBreak.QuestMap;
                    SotorPrisonBreak.Open(opened);
                    if (!SotorPrisonBreak.UseOld && SotorNativePrisonBreak.Extras)
                        return $"The prison break (full: native's mission, the Countess at the door, the Blood Dragon, the Elder's guards) for {spouse.Name} "
                               + $"on the {opened} map, in {SotorTownMassacre.Seat()?.Name}'s prison{(skip ? ", straight in" : "")}. Others: prison plain (native's own), prison old.";
                    if (!SotorPrisonBreak.UseOld)
                        return $"Native's own prison break for {spouse.Name} on the {opened} map, in {SotorTownMassacre.Seat()?.Name}'s prison "
                               + $"(step {SotorBloodPath.Step}, the Countess's way){(skip ? ", straight in" : ", her plan on the map first")}. Others: prison (full), prison old.";
                    return $"The prison break for {spouse.Name} on the {opened} map{(opened != SotorPrisonBreak.QuestMap ? $" (a test; the quest uses {SotorPrisonBreak.QuestMap})" : "")} "
                           + $"(step {SotorBloodPath.Step}, the Countess's way){(skip ? ", straight in" : ", the Countess at the door")} (the old hand-built mission).";
                }
                case "road":
                    SotorKeepRoad.Open();
                    return "The road to the keep (the Elder's way): from the siege's start through the town at war to the keep's door.";
                case "spar":
                    SotorCountessNight.Open(SotorCountessNight.Mode.Spar);
                    return "Rowan's last spar in the keep's courtyard.";
                case "schism":
                    int s = args.Count > 1 && args[1].StartsWith("c", StringComparison.OrdinalIgnoreCase) ? SotorBloodPath.SchismCountess : SotorBloodPath.SchismElder;
                    if (SotorBloodPath.Step < SotorBloodPath.WeddingDone) SotorBloodPath.Set(SotorBloodPath.KStep, SotorBloodPath.WeddingDone);
                    SotorBloodEnd.Choose(s);
                    return "Step " + SotorBloodPath.Step + ", the " + (s == SotorBloodPath.SchismElder ? "Elder's" : "Countess's") + " way.";
                case "reset":
                    SotorBloodPath.Set(SotorBloodPath.KStep, SotorBloodPath.Furnished);
                    foreach (string k in new[] { SotorBloodPath.KSchism, SotorBloodPath.KCourtyardRowan, SotorBloodPath.KElderEnd, SotorCountessNight.KCountessEnd,
                                                 SotorBloodEnd.KReckoned, SotorBloodEnd.KExiled, SotorBloodPath.KIsKing, SotorBloodEnd.KAgainstElder,
                                                 SotorBloodEnd.KHeardKnight, SotorBloodEnd.KBriefed, SotorBloodEnd.KHalderEnd, SotorBloodEnd.KSeatSacked })
                        SotorBloodPath.Set(k, 0);
                    return "Back to step " + SotorBloodPath.Furnished + " (the keep furnished); the end's choices cleared.";
                default:
                    return $"Path of Blood's end: step {SotorBloodPath.Step}, schism {SotorBloodPath.Get(SotorBloodPath.KSchism)}, seat "
                           + $"{SotorTownMassacre.Seat()?.Name?.ToString() ?? "-"}, Rowan at the courtyard {SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan)}, "
                           + $"the Elder {SotorBloodPath.Get(SotorBloodPath.KElderEnd)}, the Countess {SotorBloodPath.Get(SotorCountessNight.KCountessEnd)}, "
                           + $"the prison's map {SotorPrisonBreak.QuestMap}. "
                           + "Commands: status, wedding, massacre, prison [skip], prison maps, stealth, night, road, returns, spar, challenge, reckoning, schism elder|countess, reset.";
            }
        }
    }
}
