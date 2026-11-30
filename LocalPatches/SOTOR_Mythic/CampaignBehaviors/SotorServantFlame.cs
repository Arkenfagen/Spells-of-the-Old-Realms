using System;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Extensions;
using SOTOR.Quests;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServantFlame
    {
        public const string Id = SotorMentorHeroes.FlameId;

        public const string KMet = "srv_flame_met";
        public const string KNamed = "srv_flame_named";
        public const string KMortal = "srv_flame_mortal";
        public const string KAtPrefix = "srv_flame_at:";
        public const string KFreed = "srv_flame_free";

        public const int HallGuards = 22;
        private const int NearbyChoices = 4;

        public const string KMovedDue = "srv_flame_moved";
        public const string KMovedLines = "srv_flame_moved_n";
        public const int MovedLines = 4;

        public const string KEscapedDue = "srv_flame_escaped";

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static int Get(string key) => B?.Get(key) ?? 0;

        private static void Set(string key, int value) => B?.SetValue(key, value);

        private static SotorMythicQuest Quest => SotorMythicQuest.Active(SotorPath.Lich);

        public static Hero Find() => Campaign.Current?.CampaignObjectManager?.Find<Hero>(Id);

        public static bool Met => Get(KMet) > 0;
        public static bool Named => Get(KNamed) > 0;
        public static bool Protected => Get(KMortal) == 0;
        public static bool Freed => Get(KFreed) > 0;

        public static bool Wanted => SotorServantInterlude.Open && SotorServantInterlude.Road >= SotorServantInterlude.Fetching && !Freed;

        public static bool Taken
        {
            get
            {
                Hero h = Find();
                return h != null && h.IsAlive && h.IsPrisoner;
            }
        }

        public static bool InYourPrisoners
        {
            get
            {
                Hero h = Find();
                return h != null && h.IsAlive && h.IsPrisoner && h.PartyBelongedToAsPrisoner == PartyBase.MainParty;
            }
        }

        internal static void AfterGet(Hero hero)
        {
            ApplyName(hero);
            GiveLore(hero);
            if (Met)
            {
                if (hero.HiddenInEncyclopedia) hero.HiddenInEncyclopedia = false;
                if (!hero.HasMet) hero.SetHasMet();
            }
        }

        internal static void ApplyName(Hero hero)
        {
            if (hero == null) return;
            try
            {
                TextObject name = SotorText.GetObject(Named ? "sotor_servant_name_sycorax" : "sotor_servant_name_claribel");
                if (hero.Name != null && hero.Name.ToString() == name.ToString()) return;
                string was = hero.Name?.ToString();
                hero.SetName(name, name);
                SotorLog.Info($"Servant's flame: {Id} is now '{name}' (was '{was}').");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: her name could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void GiveLore(Hero hero)
        {
            try
            {
                var info = hero.GetExtendedInfo();
                if (info == null) return;
                if (!info.HasLore(SotorLores.LoreOfNecromancy)) info.AddLore(SotorLores.LoreOfNecromancy);
                int added = 0;
                foreach (var template in AbilityFactory.GetTemplatesByLore(SotorLores.LoreOfNecromancy))
                {
                    if (template?.StringID == null || info.HasSpell(template.StringID)) continue;
                    info.AddSpell(template.StringID);
                    added++;
                }
                if (added > 0) SotorLog.Info($"Servant's flame: {Id} knows the Lore of Necromancy ({added} spell(s) given).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: her lore could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void MarkMet()
        {
            if (Met || B == null) return;
            Set(KMet, 1);
            Hero hero = Find();
            if (hero == null) return;
            if (hero.HiddenInEncyclopedia) hero.HiddenInEncyclopedia = false;
            if (hero.CharacterObject != null) hero.CharacterObject.HiddenInEncyclopedia = false;
            if (!hero.HasMet) hero.SetHasMet();
            SotorLog.Info($"Servant's flame: {Id} has been seen; her encyclopedia page is open.");
        }

        public static void Reveal()
        {
            if (B == null) return;
            Set(KNamed, 1);
            ApplyName(Find());
            SotorLog.Info("Servant's flame: she is Sycorax now.");
        }

        public static void WalkFree(string why)
        {
            if (B == null) return;
            Set(KFreed, 1);
            Hero h = Find();
            if (h != null && h.IsAlive)
            {
                _returning = true;
                try
                {
                    if (h.IsPrisoner) EndCaptivityAction.ApplyByEscape(h, null, false);
                    if (h.CurrentSettlement != null) LeaveSettlementAction.ApplyForCharacterOnly(h);
                    if (h.PartyBelongedTo != null) h.PartyBelongedTo.MemberRoster.AddToCounts(h.CharacterObject, -1);
                    if (h.Clan != null) h.Clan = null;
                    if (h.HeroState != Hero.CharacterStates.Disabled) h.ChangeState(Hero.CharacterStates.Disabled);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant's flame: she could not be set free ({why}; {ex.GetType().Name}): {ex.Message}");
                }
                finally
                {
                    _returning = false;
                }
            }
            Settlement keep = Keep;
            if (keep != null) Quest?.Untrack(keep);
            MarkKeep();
            SotorLog.Info($"Servant's flame: {h?.Name?.ToString() ?? Id} walked out free and is gone for good ({why}).");
        }

        public static void LiftProtection()
        {
            if (B == null) return;
            Set(KMortal, 1);
            SotorLog.Info("Servant's flame: her protection is lifted.");
        }

        public static void Protect()
        {
            if (B == null) return;
            Set(KMortal, 0);
            SotorLog.Info("Servant's flame: protected again (the execution was put off).");
        }

        public static bool Executed(string why)
        {
            Hero h = Find();
            if (h == null || !h.IsAlive) return true;
            LiftProtection();
            string was = SotorMentorHeroes.StoryDeathOf;
            SotorMentorHeroes.StoryDeathOf = h.StringId;
            _returning = true;
            try
            {
                KillCharacterAction.ApplyByExecution(h, Hero.MainHero, true, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: her execution failed ({why}; {ex.GetType().Name}): {ex.Message}");
            }
            finally
            {
                SotorMentorHeroes.StoryDeathOf = was;
                _returning = false;
            }
            Settlement keep = Keep;
            if (keep != null) Quest?.Untrack(keep);
            MarkKeep();
            SotorLog.Info($"Servant's flame: {h.Name} {(h.IsAlive ? "is STILL ALIVE (native refused)" : "is executed")} ({why}).");
            return !h.IsAlive;
        }

        public static Settlement Keep
        {
            get
            {
                var b = B;
                if (b == null) return null;
                foreach (var kv in b.CountersStartingWith(KAtPrefix))
                    if (kv.Value > 0) return Settlement.Find(kv.Key.Substring(KAtPrefix.Length));
                return null;
            }
        }

        internal static Settlement PickKeep()
        {
            Settlement keep = Keep;
            var b = B;
            if (keep != null || b == null) return keep;
            try
            {
                var near = NearbyKeeps(b);
                if (near.Count == 0) return null;
                keep = near[MBRandom.RandomInt(near.Count)];
                SetKeep(b, keep);
                SotorLog.Info($"Servant's flame: Lady Claribel stays in {keep.Name}'s keep ({keep.StringId}).");
                return keep;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: her keep could not be picked ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private static System.Collections.Generic.List<Settlement> NearbyKeeps(SotorMythicPathBehavior b)
        {
            Settlement sanctum = string.IsNullOrEmpty(b.SanctumId) ? null : Settlement.Find(b.SanctumId);
            Vec2 at = sanctum != null ? sanctum.GetPosition2D : MobileParty.MainParty?.GetPosition2D ?? Vec2.Zero;
            return Settlement.All
                .Where(s => s != null && (s.IsTown || s.IsCastle) && !s.IsUnderSiege && s.OwnerClan != Clan.PlayerClan
                            && s.LocationComplex?.GetLocationWithId("lordshall") != null && SotorLichBarrowTips.Reachable(s))
                .OrderBy(s => s.GetPosition2D.DistanceSquared(at)).Take(NearbyChoices).ToList();
        }

        private static void SetKeep(SotorMythicPathBehavior b, Settlement keep)
        {
            foreach (var kv in b.CountersStartingWith(KAtPrefix).ToList()) b.RemoveCounter(kv.Key);
            b.SetValue(KAtPrefix + keep.StringId, 1);
        }

        internal static Settlement MoveKeep(string why)
        {
            var b = B;
            if (b == null) return null;
            Settlement was = Keep;
            try
            {
                Settlement keep = OtherKeep(b, was);
                if (keep == null) return null;
                if (keep != was)
                {
                    if (was != null) Quest?.Untrack(was);
                    SetKeep(b, keep);
                }
                Set(KMovedDue, 1);
                MarkKeep();
                SotorServantInterlude.OnMoved();
                SotorLog.Info($"Servant's flame: she moved from {was?.Name?.ToString() ?? "-"} to {keep.Name}'s keep ({keep.StringId}; {why})"
                              + $"{(keep == was ? ", the one choice left" : "")}; his line is owed.");
                return keep;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: she could not move ({why}; {ex.GetType().Name}): {ex.Message}");
                return was;
            }
        }

        private static Settlement OtherKeep(SotorMythicPathBehavior b, Settlement was)
        {
            var others = NearbyKeeps(b).Where(s => s != was).ToList();
            return others.Count > 0 ? others[MBRandom.RandomInt(others.Count)] : was;
        }

        internal static void GotAway(string why)
        {
            var b = B;
            if (b != null && Wanted && SotorServantInterlude.WasTaken)
            {
                Settlement was = Keep;
                try
                {
                    Settlement keep = OtherKeep(b, was);
                    if (keep != null && keep != was)
                    {
                        if (was != null) Quest?.Untrack(was);
                        SetKeep(b, keep);
                    }
                    Set(KMovedDue, 0);
                    Set(KEscapedDue, 1);
                    SotorServantInterlude.OnLost();
                    SotorLog.Info($"Servant's flame: she got away ({why}) to {Keep?.Name?.ToString() ?? "-"}'s keep ({Keep?.StringId ?? "-"}); "
                                  + "unmarked until his line names it.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant's flame: her escape could not be set up ({why}; {ex.GetType().Name}): {ex.Message}");
                }
            }
            MarkKeep();
        }

        public static bool EscapedDue => Get(KEscapedDue) > 0 && Wanted && !Taken;

        public static void EscapedSaid()
        {
            Set(KEscapedDue, 0);
            MarkKeep();
            SotorServantInterlude.OnMoved();
            SotorLog.Info($"Servant's flame: his escape line said; {Keep?.Name?.ToString() ?? "-"} marked.");
        }

        public static bool MovedDue => Get(KMovedDue) > 0 && Wanted && !Taken;

        public static int MovedLine => Get(KMovedLines) % MovedLines;

        public static void MovedSaid()
        {
            Set(KMovedDue, 0);
            Set(KMovedLines, Get(KMovedLines) + 1);
            SotorServant.Set(SotorServant.KDeathsSeen, Get(SotorMythicPathBehavior.KLichDeaths));
            SotorLog.Info($"Servant's flame: his moved line {(Get(KMovedLines) - 1) % MovedLines + 1} said.");
        }

        internal static bool LostTheNight(Settlement where, string why)
        {
            try
            {
                if (!SotorMythicPathBehavior.IsLich(Hero.MainHero)) return false;
                SotorLichDeath.ForceDeath("fell on Lady Claribel's night, " + why, where?.Culture);
                if (!SotorLichDeath.Pending) return false;

                if (!Taken) MoveKeep(why);
                SotorBloodEndFlow.OpenAfterThisMission(LeaveForThePool, "the lich's way to his pool");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: the lost night failed ({why}; {ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private static void LeaveForThePool()
        {
            try
            {
                if (!SotorLichDeath.Pending) return;
                if (PlayerEncounter.Current != null)
                {
                    if (MobileParty.MainParty?.CurrentSettlement != null) PlayerEncounter.LeaveSettlement();
                    PlayerEncounter.Finish(true);
                }
                else if (Campaign.Current?.CurrentMenuContext != null) GameMenu.ExitToLast();
                SotorLog.Info("Servant's flame: out of the settlement; the phylactery takes you home.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: leaving the settlement for the pool failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static bool SetNames()
        {
            try
            {
                Hero h = SotorMentorHeroes.Flame(true);
                if (h?.CharacterObject != null)
                {
                    StringHelpers.SetCharacterProperties("FLAME", h.CharacterObject);
                    MBTextManager.SetTextVariable("FLAME_NAME", h.Name);
                }
                Settlement keep = PickKeep();
                MBTextManager.SetTextVariable("SETTLEMENT", keep?.Name ?? TextObject.GetEmpty());
            }
            catch
            {

            }
            return true;
        }

        public static bool NightOpen()
        {
            Hero h = Find();
            Settlement s = Settlement.CurrentSettlement;
            Settlement keep = Keep;
            return Wanted && h != null && h.IsAlive && !h.IsPrisoner && s != null && s == keep && Get(KEscapedDue) == 0
                   && LocationComplex.Current?.GetLocationWithId("lordshall") != null;
        }

        private static Settlement _marked;

        internal static void MarkKeep()
        {
            try
            {

                Settlement want = Wanted && !Taken && Get(KEscapedDue) == 0 ? Keep : null;
                var tracker = Campaign.Current?.VisualTrackerManager;
                if (tracker != null)
                {
                    if (_marked != null && _marked != want && tracker.CheckTracked(_marked)) tracker.RemoveTrackedObject(_marked);
                    if (want != null && !tracker.CheckTracked(want)) tracker.RegisterObject(want);
                }
                Settlement keep = Keep;
                if (want != null && !SotorServantInterlude.Extra) Quest?.Track(want);
                else if (keep != null) Quest?.Untrack(keep);
                _marked = want;
            }
            catch
            {

            }
        }

        internal static void Take(string why)
        {
            try
            {
                Hero h = SotorMentorHeroes.Flame(true);
                if (h == null || !h.IsAlive || h.IsPrisoner || PartyBase.MainParty == null) return;
                if (h.CurrentSettlement != null) LeaveSettlementAction.ApplyForCharacterOnly(h);
                if (h.PartyBelongedTo != null) h.PartyBelongedTo.MemberRoster.AddToCounts(h.CharacterObject, -1);
                TakePrisonerAction.Apply(PartyBase.MainParty, h);

                Set(KMovedDue, 0);
                Set(KEscapedDue, 0);
                MarkMet();
                SotorLog.Info($"Servant's flame: {h.Name} is your prisoner ({why}).");
                SotorServantInterlude.OnTaken();
                MarkKeep();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: she could not be taken ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool _returning;

        public const string KRetake = "srv_flame_retake";
        private static PartyBase _retakeInto;

        internal static void OnReleased(Hero prisoner, PartyBase party, EndCaptivityDetail detail)
        {
            if (prisoner == null || prisoner.StringId != Id || !prisoner.IsAlive || _returning || Freed) return;
            bool peace = detail == EndCaptivityDetail.ReleasedAfterPeace && Yours(party);
            BackToHerKeep(peace ? "freed by a peace; taken back next hour" : "released from captivity (" + detail + ")", quiet: peace);
            if (!peace) return;
            Set(KRetake, 1);
            _retakeInto = party;
        }

        private static bool Yours(PartyBase p)
        {
            if (p == null) return false;
            if (p == PartyBase.MainParty) return true;
            if (p.IsSettlement) return p.Settlement?.OwnerClan == Clan.PlayerClan;
            return p.IsMobile && p.MobileParty?.ActualClan == Clan.PlayerClan;
        }

        private static void Retake()
        {
            Set(KRetake, 0);
            Hero h = Find();
            PartyBase into = Yours(_retakeInto) && (_retakeInto.IsSettlement || _retakeInto.MobileParty?.IsActive == true) ? _retakeInto : PartyBase.MainParty;
            _retakeInto = null;
            if (h == null || !h.IsAlive || h.IsPrisoner || into == null || !Wanted) return;
            try
            {
                TakePrisonerAction.Apply(into, h);
                SotorLog.Info($"Servant's flame: {h.Name} taken back into {into.Name} after a peace freed her.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: she could not be taken back ({ex.GetType().Name}): {ex.Message}; she got away.");
                GotAway("not taken back after a peace");
            }
        }

        internal static void BackToHerKeep(string why, bool quiet = false)
        {
            Hero h = Find();
            if (h == null || !h.IsAlive || _returning) return;
            _returning = true;
            try
            {
                if (h.IsPrisoner) EndCaptivityAction.ApplyByEscape(h, null, false);
                if (h.CurrentSettlement != null) LeaveSettlementAction.ApplyForCharacterOnly(h);
                if (h.PartyBelongedTo != null) h.PartyBelongedTo.MemberRoster.AddToCounts(h.CharacterObject, -1);
                if (h.Clan != null) h.Clan = null;
                if (h.HeroState != Hero.CharacterStates.Disabled) h.ChangeState(Hero.CharacterStates.Disabled);
                SotorLog.Info($"Servant's flame: {h.Name} is back in her keep ({why}).");

                if (!quiet) SotorServantTrial.ForgetGuilty(why);
                if (!quiet) GotAway(why);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: she could not be put back ({why}; {ex.GetType().Name}): {ex.Message}");
            }
            finally
            {
                _returning = false;
            }
        }

        private static bool HeldByYou(Hero h)
        {
            PartyBase p = h?.PartyBelongedToAsPrisoner;
            if (p == null) return false;
            if (p == PartyBase.MainParty) return true;
            if (p.IsSettlement) return p.Settlement?.OwnerClan == Clan.PlayerClan;
            return p.IsMobile && p.MobileParty?.ActualClan == Clan.PlayerClan;
        }

        internal static void Check(string when)
        {
            try
            {
                Hero h = Find();
                if (h == null || !h.IsAlive || SotorServantInterlude.Over || Freed) return;
                if (Get(KRetake) > 0 && !h.IsPrisoner && h.HeroState == Hero.CharacterStates.Disabled)
                {
                    Retake();
                    if (!h.IsPrisoner) GotAway("not taken back after a peace");
                }
                if (h.IsPrisoner)
                {
                    if (!HeldByYou(h)) BackToHerKeep("held by " + (h.PartyBelongedToAsPrisoner?.Name?.ToString() ?? "someone") + ", " + when);
                }
                else if (h.HeroState != Hero.CharacterStates.Disabled || h.PartyBelongedTo != null || h.CurrentSettlement != null)
                {
                    BackToHerKeep("loose on the map, " + when);
                }
                MarkKeep();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant's flame: the check failed ({when}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void AddMenuOptions(CampaignGameStarter starter)
        {
            foreach (string menu in new[] { "town", "castle" })
            {
                try
                {

                    starter.AddGameMenuOption(menu, "sotor_srv_flame_enter_" + menu, SotorText.Get("sotor_servant_ki_opt_enter"),
                        args =>
                        {
                            if (!NightOpen()) return false;
                            SetNames();
                            args.optionLeaveType = GameMenuOption.LeaveType.Mission;

                            if (!SotorKeepInfiltrationBehavior.IsNight())
                            {
                                args.IsEnabled = false;
                                args.Tooltip = SotorText.GetObject("sotor_vp2_ki_night");
                            }
                            return true;
                        },
                        args =>
                        {
                            try
                            {
                                SotorKeepInfiltration.FlameNight = true;
                                SotorKeepApproach.Open();
                            }
                            catch (Exception ex)
                            {
                                SotorLog.Warn($"Servant's flame: the keep could not be opened ({ex.GetType().Name}): {ex.Message}");
                            }
                        },
                        false, 4, false);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant's flame: the way in could not be added to {menu} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        public static string Describe()
        {
            Hero h = Find();
            Settlement keep = Keep;
            return $"flame: {(h == null ? "no hero yet" : $"'{h.Name}', {h.HeroState}{(h.IsPrisoner ? $" (prisoner of {h.PartyBelongedToAsPrisoner?.Name})" : "")}")}; "
                   + $"keep {keep?.Name?.ToString() ?? "-"} ({keep?.StringId ?? "-"}), wanted {Wanted}, met {Get(KMet)}, named {Get(KNamed)}, protected {Protected}, freed {Freed}, "
                   + $"moved line owed {MovedDue} (next {MovedLine + 1} of {MovedLines}), escape line owed {EscapedDue}";
        }

        internal static void Forget(SotorMythicPathBehavior b)
        {
            if (b == null) return;
            Settlement keep = Keep;
            if (keep != null) Quest?.Untrack(keep);
            foreach (var kv in b.CountersStartingWith(KAtPrefix).ToList()) b.RemoveCounter(kv.Key);
            foreach (string k in new[] { KMet, KNamed, KMortal, KFreed, KMovedDue, KMovedLines, KEscapedDue }) b.RemoveCounter(k);
            Hero h = Find();
            if (h != null && h.IsAlive && h.HeroState != Hero.CharacterStates.Disabled) BackToHerKeep("the console's reset");
            MarkKeep();
        }
    }
}
