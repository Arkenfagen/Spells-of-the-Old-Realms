using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServant
    {
        public const string Id = SotorMentorHeroes.ServantId;

        public const string KBeaten = "srv_beaten";
        public const string KYield = "srv_yield";
        public const string KMeeting = "srv_meeting";
        public const string KMeet6 = "srv_meet6";
        public const string KAck = "srv_ack";
        public const string KDeathsSeen = "srv_deaths_seen";
        public const string KDiedLines = "srv_died_lines";
        public const string KNamed = "srv_named";
        public const string KMet = "srv_met";
        public const string KStageLine = "srv_sl_";
        public const string KVignette = "srv_v";
        public const string KLairFrom = "srv_lair_from";
        public const string KGmWent = "srv_gm_went";
        public const string KGmBack = "srv_gm_back";
        public const string KLair = "srv_lair";

        public const string KCalibanHere = "clb_here";
        public const string KCalibanNamed = "clb_named";

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        internal static int Get(string key) => B?.Get(key) ?? 0;

        internal static void Set(string key, int value) => B?.SetValue(key, value);

        public static bool Met => Get(KMet) > 0;

        public static bool Yielded => Get(KYield) == 1 || Get(KMeeting) > 0;

        public static bool CalibanInSanctum => Get(KCalibanHere) > 0;
        public static bool CalibanNamed => Get(KCalibanNamed) > 0;

        public static Hero Find() => Campaign.Current?.CampaignObjectManager?.Find<Hero>(Id);

        private static bool Yours(Hero hero) => hero?.Clan != null && hero.Clan == Clan.PlayerClan;

        public static Settlement HisBarrow()
        {
            var b = B;
            if (b == null || string.IsNullOrEmpty(b.QuestBarrowId)) return null;
            Settlement s = Settlement.Find(b.QuestBarrowId);
            return s != null && s.IsHideout && SotorRestlessCryptBehavior.IsCrypt(s) && b.SanctumId != s.StringId ? s : null;
        }

        public static bool IsHisBarrow(Settlement s) => s != null && HisBarrow() == s;

        public static bool ClaimPending
        {
            get
            {
                var b = B;
                return b != null && b.Path == SotorPath.Lich && b.Step == SotorPathStep.Accepted && string.IsNullOrEmpty(b.SanctumId);
            }
        }

        public static bool LivesInSanctum
        {
            get
            {
                var b = B;
                if (b == null || b.Path != SotorPath.Lich || string.IsNullOrEmpty(b.SanctumId)) return false;
                if (b.Step != SotorPathStep.Accepted && b.Step != SotorPathStep.Risen) return false;

                if (SotorServantInterlude.Over) return false;
                Hero hero = Find();
                return hero == null || !Yours(hero);
            }
        }

        public static bool CompanionAtBroom
        {
            get
            {
                var b = B;
                if (b == null || b.Path != SotorPath.Lich || string.IsNullOrEmpty(b.SanctumId) || !SotorServantInterlude.Over) return false;
                if (SotorServantCompanion.Released) return false;
                Hero hero = Find();

                return hero != null && hero.IsAlive && hero.CharacterObject != null && hero.Clan != null && hero.Clan == Clan.PlayerClan;
            }
        }

        public static bool AtHisBroom => LivesInSanctum || CompanionAtBroom;

        public static bool V7Due(out Hero hero)
        {
            hero = Find();
            var b = B;
            if (b == null || b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen || !CompanionAtBroom) return false;
            int end = SotorServantInterlude.Ending;
            if (end != SotorServantInterlude.EndKilled && end != SotorServantInterlude.EndRisen && end != SotorServantInterlude.EndRaisedPlain) return false;
            if (Get(KVignette + 7) > 0) return false;
            return b.Get(SotorMythicPathBehavior.KGravemootDone) == 0 && b.Get(SotorGravemootInvitation.KInvite) != SotorGravemootInvitation.Failed;
        }

        internal static void GravemootAfterTalkHeard()
        {
            if (Get(KLairFrom) > 0) return;
            Set(KLairFrom, (int)CampaignTime.Now.ToHours + 1);
        }

        public const int LairAfterDays = 3;

        public static bool LairDue
        {
            get
            {
                var b = B;
                if (b == null || b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen || Get(KLair) > 0) return false;
                int from = Get(KLairFrom);
                return from > 0 && (int)CampaignTime.Now.ToHours >= from - 1 + LairAfterDays * 24;
            }
        }

        public static void LairSaid(string where)
        {
            Set(KLair, 1);
            SotorLog.Info($"Servant: the lair exchange is said ({where}); never again.");
        }

        internal static void GmWent()
        {
            if (Get(KGmWent) > 0) return;
            Set(KGmWent, 1);
            SotorLog.Info("Servant: he sneaked into the Gravemoot and stayed to the end; his line on your next Sanctum talk with him.");
        }

        public static bool GmBackDue => Get(KGmWent) > 0 && Get(KGmBack) == 0;

        public static void PrepareBarrow(Settlement s)
        {
            try { SotorRestlessCryptBehavior.SendAwayNecromancers(s); }
            catch (Exception ex) { SotorLog.Warn($"Servant: his barrow's Necromancer could not be sent away ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal static void AfterGet(Hero hero)
        {
            ApplyName(hero);
            GiveLore(hero);
            if (SotorServantCompanion.IsLesserLich) SotorMentorHeroes.LesserLichPowers(hero);
            if (Met)
            {
                if (hero.HiddenInEncyclopedia) hero.HiddenInEncyclopedia = false;
                if (!hero.HasMet) hero.SetHasMet();
            }
        }

        internal static void ApplyName(Hero hero)
        {
            try
            {
                bool lich = SotorServantCompanion.IsLesserLich && SotorServantSanctum.Current?.HoldsNameForTitle != true;
                string id = lich ? "sotor_servant_title_lich" : Yielded ? "sotor_servant_name_servant" : "sotor_servant_name_master";
                TextObject name = SotorText.GetObject(id);
                if (hero.Name != null && hero.Name.ToString() == name.ToString()) return;
                string was = hero.Name?.ToString();
                hero.SetName(name, name);
                SotorLog.Info($"Servant: {Id} is now '{name}' (was '{was}').");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: his name could not be set ({ex.GetType().Name}): {ex.Message}");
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
                if (added > 0) SotorLog.Info($"Servant: {Id} knows the Lore of Necromancy ({added} spell(s) given).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: his lore could not be set ({ex.GetType().Name}): {ex.Message}");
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
            SotorLog.Info($"Servant: {Id} has been seen; his encyclopedia page is open.");
        }

        internal static void MarkYielded(string why)
        {
            if (Yielded) return;
            Set(KYield, 1);
            Hero hero = Find();
            if (hero != null) ApplyName(hero);
            SotorLog.Info($"Servant: he is the Servant Necromancer now ({why}).");
        }

        internal static void BringIn(Settlement s)
        {
            try
            {
                if (!ClaimPending || !IsHisBarrow(s)) return;
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan == null) return;
                Hero hero = SotorMentorHeroes.Servant(true);
                if (hero == null || Yours(hero)) return;
                PrepareBarrow(s);
                if (hero.PartyBelongedTo != null && hero.PartyBelongedTo.CurrentSettlement == s) return;
                MobileParty garrison = s.Parties.Where(p => p != null && p.ActualClan == clan && p.IsActive && p.Ai.IsDisabled)
                    .OrderByDescending(p => p.MemberRoster.TotalManCount).FirstOrDefault();
                if (garrison == null)
                {
                    SotorLog.Warn($"Servant: his barrow {s.StringId} has no garrison party; its own Necromancer meets the raid.");
                    return;
                }
                if (hero.PartyBelongedTo != null || hero.IsPrisoner) StandDown("moved to his barrow");
                if (hero.Clan != clan) hero.Clan = clan;
                if (hero.HeroState != Hero.CharacterStates.Active) hero.ChangeState(Hero.CharacterStates.Active);
                AddHeroToPartyAction.Apply(hero, garrison, false);
                if (hero.HitPoints < hero.MaxHitPoints) hero.HitPoints = hero.MaxHitPoints;
                SotorLog.Info($"Servant: the Master Necromancer waits in his barrow {s.StringId} ({garrison.StringId}, {garrison.MemberRoster.TotalManCount} in it).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: he could not be put in his barrow ({ex.GetType().Name}): {ex.Message}; its own Necromancer meets the raid.");
            }
        }

        internal static void StandDown(string why)
        {
            Hero hero = Find();
            if (hero == null || Yours(hero)) return;
            try
            {
                bool changed = false;
                MobileParty party = hero.PartyBelongedTo;
                if (party != null)
                {
                    if (party.LeaderHero == hero) party.RemovePartyLeader();
                    party.MemberRoster.AddToCounts(hero.CharacterObject, -1);
                    changed = true;
                }
                if (hero.IsPrisoner)
                {
                    EndCaptivityAction.ApplyByEscape(hero);
                    changed = true;
                }
                if (hero.CurrentSettlement != null) LeaveSettlementAction.ApplyForCharacterOnly(hero);
                if (hero.Clan != null && hero.Clan.IsBanditFaction)
                {
                    hero.Clan = null;
                    changed = true;
                }
                if (hero.HeroState != Hero.CharacterStates.Disabled)
                {
                    hero.ChangeState(Hero.CharacterStates.Disabled);
                    changed = true;
                }
                if (hero.HitPoints < hero.MaxHitPoints) hero.HitPoints = hero.MaxHitPoints;
                if (changed) SotorLog.Info($"Servant: he is back in his Sanctum's state ({why}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: he could not be stood down ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void CheckIdle(string when)
        {
            Hero hero = Find();
            if (hero == null || Yours(hero)) return;

            if (SotorServantInterlude.Over) return;
            if (hero.HeroState == Hero.CharacterStates.Disabled && hero.PartyBelongedTo == null && !hero.IsPrisoner && hero.Clan == null) return;
            Settlement s = HisBarrow();
            MobileParty main = MobileParty.MainParty;
            if (s != null && ClaimPending && hero.PartyBelongedTo?.CurrentSettlement == s
                && (main?.CurrentSettlement == s || main?.MapEvent?.MapEventSettlement == s)) return;
            StandDown(when);
        }

        internal static void OnPlayerBattleEnded(MapEvent mapEvent)
        {
            try
            {
                if (mapEvent == null) return;
                Hero hero = Find();
                bool here = hero != null && hero.PartyBelongedTo != null && hero.PartyBelongedTo.MapEvent == mapEvent;

                string barrowId = B?.QuestBarrowId;
                bool atHis = mapEvent.MapEventSettlement != null && !string.IsNullOrEmpty(barrowId) && mapEvent.MapEventSettlement.StringId == barrowId;
                if (!here && !atHis) return;
                bool won = mapEvent.HasWinner && mapEvent.PlayerSide == mapEvent.WinningSide;
                if (won && atHis && Get(KBeaten) == 0)
                {
                    Set(KBeaten, 1);
                    SotorLog.Info("Servant: the Master Necromancer is beaten; he yields on the first Sanctum walk in.");
                }
                StandDown(won ? "beaten at his barrow" : "his barrow held");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: the claim fight's end failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static CharacterObject BossOf(Settlement s)
        {
            if (s == null || !IsHisBarrow(s)) return null;
            Hero hero = Find();
            if (hero == null || hero.HeroState != Hero.CharacterStates.Active) return null;
            return hero.PartyBelongedTo?.CurrentSettlement == s ? hero.CharacterObject : null;
        }

        public static bool IsServant(BasicCharacterObject c) => c != null && c.StringId == Id;

        public static string Describe()
        {
            Hero hero = Find();
            var b = B;
            return $"servant: {(hero == null ? "no hero yet" : $"'{hero.Name}', {hero.HeroState}, party {hero.PartyBelongedTo?.StringId ?? "-"}, clan {hero.Clan?.StringId ?? "-"}")}; "
                   + $"his barrow {HisBarrow()?.StringId ?? "-"} (saved {b?.QuestBarrowId ?? "-"}), Sanctum {b?.SanctumId ?? "-"}; "
                   + $"beaten {Get(KBeaten)}, yield {Get(KYield)}, meeting {Get(KMeeting)}, meet6 {Get(KMeet6)}, ack {Get(KAck)}, "
                   + $"deaths {Get(SotorMythicPathBehavior.KLichDeaths)} (spoken of {Get(KDeathsSeen)}, lines {Get(KDiedLines)}), met {Get(KMet)}, named {Get(KNamed)}";
        }

        internal static IEnumerable<string> RecordKeys()
        {
            var keys = new List<string> { KBeaten, KYield, KMeeting, KMeet6, KAck, KDeathsSeen, KDiedLines, KNamed, KLairFrom, KLair, KGmWent, KGmBack };
            var b = B;
            if (b != null)
            {
                keys.AddRange(b.CountersStartingWith(KStageLine).Select(kv => kv.Key));
                keys.AddRange(b.CountersStartingWith(KVignette).Select(kv => kv.Key));
            }
            return keys;
        }
    }

    public static class SotorServantConsole
    {
        [TaleWorlds.Library.CommandLineFunctionality.CommandLineArgumentFunction("mythic_servant", "sotor")]
        public static string Run(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var b = SotorMythicPathBehavior.Current;
            if (b == null) return "Load a campaign first.";
            string cmd = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            string arg = args != null && args.Count > 1 ? args[1].ToLowerInvariant() : "";
            try
            {
                switch (cmd)
                {
                    case "barrow":
                        LichAt(b, SotorMythicPathBehavior.LichSanctum);
                        b.EnsureServantBarrow(true);
                        return "Stage 3: " + SotorServant.Describe();
                    case "won":
                    {
                        Settlement s = Settlement.CurrentSettlement;
                        if (s == null || !s.IsHideout) return "Stand in a hideout first (it becomes your Sanctum).";
                        LichAt(b, SotorMythicPathBehavior.LichSanctum);
                        b.DebugSetSanctum(s.StringId);
                        SotorGameCompat.SpotHideout(s);
                        SotorServant.Set(SotorServant.KBeaten, 1);
                        SotorServant.Set(SotorServant.KYield, 0);
                        SotorServant.Set(SotorServant.KMeeting, 0);
                        Rename();
                        return "Your Sanctum; enter it for the yield. " + SotorServant.Describe();
                    }
                    case "yield":
                        LichAt(b, SotorMythicPathBehavior.LichSanctum);
                        SotorServant.Set(SotorServant.KYield, 0);
                        SotorServant.Set(SotorServant.KMeeting, 0);
                        Rename();
                        return "The yield on the next walk in (the Sanctum must be yours). " + SotorServant.Describe();
                    case "meet":
                        LichAt(b, SotorMythicPathBehavior.LichTomes);
                        b.SetValue(SotorMythicPathBehavior.KIntroOwed, SotorMythicPathBehavior.LichTomes);
                        SotorServant.Set(SotorServant.KMeeting, 0);
                        SotorServant.Set(SotorServant.KMeet6, 0);
                        SotorServant.Set(SotorServant.KYield, 0);
                        Rename();
                        return "Stage 4, Mort's 4.1 owed: talk to Mort or to the servant in the Sanctum.";
                    case "stage":
                        if (!int.TryParse(arg, out int n)) return "Usage: sotor.mythic_servant stage <n>";
                        LichAt(b, n);
                        ClearOpeners(b);
                        return "Stage " + b.Stage + ": " + b.Describe();
                    case "phyl":
                        if (!int.TryParse(arg, out int step) || step < 1 || step > 4) return "Usage: sotor.mythic_servant phyl <1-4>";
                        LichAt(b, SotorMythicPathBehavior.LichPhylactery);

                        b.SetPhylStep(step, step <= 2 ? 24 : 0);
                        if (step == SotorMythicPathBehavior.PhylShown) b.SetValue(SotorMythicPathBehavior.KIntroOwed, SotorMythicPathBehavior.LichPhylactery);
                        return "Stage 5, beat " + step + ": " + b.Describe();
                    case "finish":
                        LichAt(b, SotorMythicPathBehavior.LichSpouse);
                        b.SetValue(SotorMythicPathBehavior.KChamberAt, (int)CampaignTime.Now.ToHours + 24);
                        return "Stage 6, the finish day (Mort away for 24 hours).";
                    case "risen":
                        if (b.Path != SotorPath.Lich) return "Take the lich path first (sotor.mythic_servant barrow).";
                        if (b.Step == SotorPathStep.Accepted) SotorMythicTransform.RiseLich();
                        SotorServant.Set(SotorServant.KAck, 0);
                        return "Risen; his acknowledgment on your next talk. " + b.Describe();
                    case "died":
                        b.Add(SotorMythicPathBehavior.KLichDeaths, 1);
                        return "Deaths: " + b.Get(SotorMythicPathBehavior.KLichDeaths) + " (he has spoken of " + SotorServant.Get(SotorServant.KDeathsSeen) + ").";
                    case "club":
                        if (b.Step != SotorPathStep.Risen) return "Rise first (sotor.mythic_servant risen).";
                        b.SetFlag(SotorMythicPathBehavior.KAwake, true);
                        SOTOR.AbilitySystem.Missions.SotorMythicBaseMission.ForceVisitor = true;
                        return "The book club on your next visit: the servant sweeps by the cage.";
                    case "replay":
                        ClearOpeners(b);
                        SotorServant.Set(SotorServant.KMeet6, 0);
                        SotorServant.Set(SotorServant.KAck, 0);
                        SotorServant.Set(SotorServant.KDiedLines, 0);
                        return "His once-only lines and Mort's orders will play again.";
                    case "name":

                        if (arg != "master" && arg != "servant")
                            return "Usage: sotor.mythic_servant name master|servant (a lesser lich is the Servant Lich: rise). Named: "
                                   + (SotorServant.Find()?.Name?.ToString() ?? "(no hero yet)");
                        SotorServant.Set(SotorServant.KYield, arg == "servant" ? 1 : 0);
                        if (arg == "master") SotorServant.Set(SotorServant.KMeeting, 0);
                        Rename();
                        return "Named: " + (SotorServant.Find()?.Name?.ToString() ?? "(no hero yet)");
                    case "v7":
                        b.RemoveCounter(SotorServant.KVignette + 7);
                        return $"Mort's v7 owed; due now: {SotorServant.V7Due(out _)} (risen, the interlude over with him raised, alive and not "
                               + "released, the Gravemoot not held), on your next Sanctum visit: click him at his broom with Mort near. " + SotorServant.Describe();
                    case "lair":
                        SotorServant.Set(SotorServant.KLairFrom, Math.Max(1, (int)CampaignTime.Now.ToHours + 1 - SotorServant.LairAfterDays * 24));
                        SotorServant.Set(SotorServant.KLair, 0);
                        return $"The lair exchange is due: {SotorServant.LairDue} (risen); his next Sanctum talk, or his road talk if he rides with you.";
                    case "gm":
                    {
                        string state = $"at the Gravemoot: {SOTOR.AbilitySystem.Missions.SotorGravemootMarket.ServantLichDue} (a lesser lich of your clan, "
                                       + $"alive, not released); stayed to the end {SotorServant.Get(SotorServant.KGmWent)}, back line said {SotorServant.Get(SotorServant.KGmBack)}.";
                        if (arg == "back")
                        {
                            SotorServant.Set(SotorServant.KGmWent, 1);
                            SotorServant.Set(SotorServant.KGmBack, 0);
                            return "His line back from the Gravemoot on your next Sanctum talk with him (Mort's answer if Mort is near). " + state;
                        }
                        if (arg != "here" && arg != "after") return "Usage: sotor.mythic_servant gm [here|after|back]. Servant Lich " + state;
                        if (TaleWorlds.MountAndBlade.Mission.Current != null) return "Leave the current scene first (run this from the campaign map).";
                        if (!SOTOR.AbilitySystem.Missions.SotorGravemootMarket.ServantLichDue)
                            return "He is not a lesser lich of your clan (sotor.mythic_servant rise first); he stays home. Servant Lich " + state;
                        if (arg == "after") SOTOR.AbilitySystem.Missions.SotorGravemootMarket.PendingResult = SOTOR.AbilitySystem.Missions.SotorGravemootMarket.Result.YouWon;
                        SOTOR.AbilitySystem.Missions.SotorGravemootMarket.Open();
                        return arg == "after"
                            ? "The Gravemoot's market after the final (you won): the result's scene, then talk to him by the juice stall."
                            : "The Gravemoot's market before the tournament: he is by the juice stall; talk to the Count (after his exchange with the Elder) for four and a half.";
                    }
                    case "reset":
                        foreach (string k in SotorServant.RecordKeys().ToList()) b.RemoveCounter(k);
                        SotorServantRoads.Forget(b);
                        SotorServantInterlude.Forget(b);
                        b.RemoveCounter(SotorServant.KMet);
                        Rename();
                        return "His record is forgotten. " + SotorServant.Describe();
                    default:

                        string trial = SotorServantTrial.Console(b, cmd, arg, args != null && args.Count > 2 ? args[2].ToLowerInvariant() : "");
                        if (trial != null) return trial;

                        string comp = SotorServantCompanion.Console(b, cmd, arg);
                        if (comp != null) return comp;

                        string interlude = SotorServantInterlude.Console(b, cmd, arg);
                        if (interlude != null) return interlude;

                        string road = SotorServantRoads.Console(b, cmd, arg);
                        if (road != null) return road;
                        return SotorServant.Describe() + ". Commands: status, barrow, won, yield, meet, stage <n>, phyl <1-4>, finish, risen, died, club, "
                               + "replay, name master|servant, v7, lair, gm [here|after|back], reset; roads, notes offer|take|win|handin, teach jab|warpstone, cache offer|yes|no, "
                               + "tips [reset], shop [restock|estate], hire [restock]; ask, interlude [reset], flame where|place|take|free|fail|move, kill; "
                               + "trial [start] | guilty | points <0-4> | verdict guilty|acquit | duel | raise | altar | reset | status; "
                               + "chase [win|lose], sentence, rise; gem give|take, companion, release, sweeper, title [give|reset].";
                }
            }
            catch (Exception ex)
            {
                return $"Failed: {ex.GetType().Name}: {ex.Message}";
            }
        }

        private static void LichAt(SotorMythicPathBehavior b, int stage)
        {
            if (b.Path != SotorPath.Lich) b.DebugBegin(SotorPath.Lich);
            b.DebugSetStage(stage);
        }

        private static void ClearOpeners(SotorMythicPathBehavior b)
        {
            foreach (var kv in b.CountersStartingWith(SotorServant.KStageLine)) b.RemoveCounter(kv.Key);
            foreach (var kv in b.CountersStartingWith(SotorServant.KVignette)) b.RemoveCounter(kv.Key);
        }

        private static void Rename()
        {
            Hero hero = SotorServant.Find();
            if (hero != null) SotorServant.ApplyName(hero);
        }
    }

    public class SotorServantBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, OnGameMenuOpened);
            CampaignEvents.OnSettlementLeftEvent.AddNonSerializedListener(this, (party, s) =>
            {
                if (party == MobileParty.MainParty) SotorServant.CheckIdle("the player left " + (s?.StringId ?? "a settlement"));
            });
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, SotorServant.OnPlayerBattleEnded);
            CampaignEvents.MapEventEnded.AddNonSerializedListener(this, me => SotorServant.CheckIdle("a fight ended"));
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, () => SotorServant.CheckIdle("the hour"));
            CampaignEvents.ConversationEnded.AddNonSerializedListener(this, agents => SotorServantDialogs.OnTalkEnded());
        }

        public override void SyncData(IDataStore dataStore) { }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            try
            {
                SotorServantDialogs.Add(starter);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: his talks could not be added ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {

                SotorServantTrialDialogs.Add(starter);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: the trial's talks could not be added ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {

                var b = SotorMythicPathBehavior.Current;
                if (b != null && b.Path == SotorPath.Lich && b.Step == SotorPathStep.Accepted && b.Stage == SotorMythicPathBehavior.LichSanctum
                    && string.IsNullOrEmpty(b.SanctumId))
                    b.EnsureServantBarrow(true);
                SotorServant.CheckIdle("the session launched");
                SotorLog.Info("Servant: " + SotorServant.Describe());
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: the launch check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnGameMenuOpened(TaleWorlds.CampaignSystem.GameMenus.MenuCallbackArgs args)
        {
            try
            {
                string menu = args?.MenuContext?.GameMenu?.StringId;
                Settlement s = Settlement.CurrentSettlement;
                if (menu == "hideout_place" && SotorServant.IsHisBarrow(s)) SotorServant.BringIn(s);
                else SotorServant.CheckIdle("the menu " + menu);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: the menu check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
