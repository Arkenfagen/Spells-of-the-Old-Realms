using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Quests;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServantInterlude
    {
        public const string KRoad = "srv_il";
        public const string KEnd = "srv_il_end";
        public const string KLog = "srv_il_log";
        public const string KKilledLine = "srv_il_killed_line";

        public const int Asked = 1, Fetching = 2;
        public const int EndKilled = 1, EndRisen = 2, EndRaisedPlain = 3, EndAltar = 4, EndLeft = 5;

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static int Get(string key) => B?.Get(key) ?? 0;

        private static void Set(string key, int value) => B?.SetValue(key, value);

        private static SotorMythicQuest Quest => SotorMythicQuest.Active(SotorPath.Lich);

        public static int Road => Get(KRoad);
        public static int Ending => Get(KEnd);
        public static bool Over => Ending > 0;

        public static bool ServantMortal => Ending == EndKilled || Ending == EndRaisedPlain;

        public static bool Open
        {
            get
            {
                var b = B;
                if (b == null || b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen || Over) return false;
                if (b.Get(SotorMythicPathBehavior.KAwake) == 0 || b.Get(SotorMythicPathBehavior.KVisitorMet) == 0) return false;
                Hero h = SotorServant.Find();
                return h != null && h.IsAlive && SotorServant.LivesInSanctum;
            }
        }

        public static bool Extra
        {
            get
            {
                var b = B;
                return b != null && (b.Get(SotorMythicPathBehavior.KGravemootDone) > 0 || b.Get(SotorGravemootInvitation.KInvite) > 0);
            }
        }

        public static bool HoldsInvitation => Open && !Extra;

        private static bool GuestGone => !SotorMythicBaseMission.VisitorStillHere && SotorLichDialogs.BookClubVisitor == null;

        public static bool AskDue => Open && GuestGone && Road == 0;

        public static bool AskAgainDue => Open && GuestGone && Road >= Asked && !(SotorServantTrial.Built && SotorServantTrial.HoldsTheAsk);

        public static bool BriefAgainDue => AskAgainDue && Road == Asked;
        public static bool FetchingOpen => AskAgainDue && Road >= Fetching;

        public const string KMortFirst = "srv_il_mort_first";
        public static bool MortFirstDue => AskDue && Get(KMortFirst) == 0;
        public static void MortFirstSaid() => Set(KMortFirst, 1);

        private static bool Logged(int bit) => (Get(KLog) & bit) != 0;

        private static void Log(int bit, TextObject line, bool shown)
        {
            if (Logged(bit)) return;
            Set(KLog, Get(KLog) | bit);
            if (Extra || line == null) return;
            Quest?.Journal(line, shown);
        }

        internal static void CheckJournal(string when)
        {
            try
            {
                if (Open && GuestGone && !Logged(1))
                {
                    Log(1, SotorText.GetObject("sotor_servant_log_ask"), true);
                    SotorLog.Info($"Servant interlude: the ask is due ({when}){(Extra ? ", an optional extra (no journal)" : "")}.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: the journal check failed ({when}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void OnAsked()
        {
            if (Road == 0) Set(KRoad, Asked);
            if (!Logged(1)) Log(1, SotorText.GetObject("sotor_servant_log_ask"), false);
            SotorLog.Info("Servant interlude: he has asked.");
        }

        public static void NotNow() => SotorLog.Info("Servant interlude: \"Not now.\"; ask_again on his next visit's first talk.");

        public static void GetHer()
        {
            Set(KRoad, Fetching);
            Settlement keep = SotorServantFlame.PickKeep();
            SotorMentorHeroes.Flame(true);
            var line = SotorText.GetObject("sotor_servant_log_keep");
            line.SetTextVariable("SETTLEMENT", keep?.Name ?? TextObject.GetEmpty());
            Log(2, line, false);
            SotorServantFlame.MarkKeep();
            SotorLog.Info($"Servant interlude: \"I'll get her.\" Lady Claribel is in {keep?.Name?.ToString() ?? "NO KEEP"}'s keep; marked.");
        }

        internal static void OnTaken() => Log(4, SotorText.GetObject("sotor_servant_log_taken"), true);

        internal static bool WasTaken => Logged(4);

        internal static void OnLost()
        {
            if (!Logged(4)) return;
            Set(KLog, Get(KLog) & ~4);
            if (Extra) return;
            Quest?.Journal(SotorText.GetObject("sotor_servant_log_escaped"), true);
        }

        internal static void OnMoved()
        {
            if (Extra) return;
            var line = SotorText.GetObject("sotor_servant_log_keep");
            line.SetTextVariable("SETTLEMENT", SotorServantFlame.Keep?.Name ?? TextObject.GetEmpty());
            Quest?.Journal(line, false);
        }

        public static bool KillAsked;

        public static bool SparedLineDue;

        public static void AskKill()
        {
            KillAsked = true;
            SotorLog.Info("Servant interlude: \"I'm still killing you.\"; the ritual room once the talk closes.");
        }

        public static bool KilledLineDue => Get(KKilledLine) > 0;

        public static void KilledLineSaid() => Set(KKilledLine, 0);

        internal static bool RaiseHim(string where, int how = EndKilled)
        {
            Hero hero = SotorServant.Find();
            var lords = SotorUndeadLordsBehavior.Current;
            if (hero == null || lords == null || !hero.IsAlive)
            {
                SotorLog.Warn($"Servant interlude: no servant to raise ({where}).");
                return false;
            }
            SotorServant.StandDown("the rite");
            string was = SotorMentorHeroes.StoryDeathOf;
            bool ok;
            SotorMentorHeroes.StoryDeathOf = hero.StringId;
            try
            {
                ok = lords.RaiseServant(hero, where, Hero.MainHero);
            }
            finally
            {
                SotorMentorHeroes.StoryDeathOf = was;
            }
            if (!ok) return false;
            int form = how == EndRisen ? EndRisen : how == EndRaisedPlain ? EndRaisedPlain : EndKilled;

            Dress(hero, form, where);

            if (how != EndRisen) Set(KKilledLine, 1);
            End(form, where);
            SotorServant.ApplyName(hero);
            return true;
        }

        public const string KLook = "srv_il_look";
        private const int LookRags = 1, LookLich = 2;

        private static readonly (EquipmentIndex Slot, string[] Ids)[] RagsLook =
        {
            (EquipmentIndex.Body, new[] { "tattered_rags", "torn_bandit_clothes", "burlap_sack_dress" }),
            (EquipmentIndex.Head, null),
            (EquipmentIndex.Gloves, null),
            (EquipmentIndex.Leg, null),
            (EquipmentIndex.Cape, null),
        };

        private static readonly (EquipmentIndex Slot, string[] Ids)[] LichLook =
        {
            (EquipmentIndex.Body, new[] { "sotor_necromancer_robe" }),
            (EquipmentIndex.Cape, new[] { "sotor_necromancer_shoulders", "assassin_shoulder" }),
            (EquipmentIndex.Leg, new[] { "sotor_necromancer_boots" }),
            (EquipmentIndex.Head, null),
            (EquipmentIndex.Gloves, null),
        };

        private static readonly EquipmentIndex[] ArmorSlots =
            { EquipmentIndex.Head, EquipmentIndex.Body, EquipmentIndex.Leg, EquipmentIndex.Gloves, EquipmentIndex.Cape };

        private static int LookFor(int form) => form == EndRisen ? LookLich : form == EndKilled || form == EndRaisedPlain ? LookRags : 0;

        private static void Dress(Hero hero, int form, string why)
        {
            int look = LookFor(form);
            if (hero == null || look == 0 || Get(KLook) == look) return;

            Set(KLook, look);
            try
            {
                var worn = new List<string>();
                foreach (var (slot, ids) in look == LookLich ? LichLook : RagsLook)
                {
                    EquipmentElement put = default(EquipmentElement);
                    if (ids != null)
                    {
                        ItemObject item = null;
                        foreach (string id in ids)
                        {
                            item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                            if (item != null) break;
                            SotorLog.Warn($"Servant interlude: the item {id} is missing for his {(look == LookLich ? "lesser lich's" : "skeleton's")} {slot}.");
                        }
                        if (item == null)
                        {
                            SotorLog.Warn($"Servant interlude: no item for his {slot}; he keeps what he wore there.");
                            continue;
                        }
                        put = new EquipmentElement(item);
                        worn.Add(item.StringId);
                    }
                    if (hero.BattleEquipment != null) hero.BattleEquipment[slot] = put;
                    if (hero.CivilianEquipment != null) hero.CivilianEquipment[slot] = put;
                }
                SotorLog.Info($"Servant interlude: dressed as a {(look == LookLich ? "lesser lich" : "plain skeleton")} ({why}): "
                              + $"{(worn.Count > 0 ? string.Join(", ", worn) : "nothing")}, the other armor slots bare, weapons kept.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: his new look failed ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void CheckLook(string when)
        {
            try
            {
                int end = Ending;

                if (B == null || Get(KLook) != 0 || LookFor(end) == 0) return;
                Hero hero = SotorServant.Find();
                if (hero == null || !hero.IsAlive || hero.Clan == null || hero.Clan != Clan.PlayerClan) return;
                if (!WearsTroopOutfit(hero))
                {
                    Set(KLook, LookFor(end));
                    SotorLog.Info($"Servant interlude: raised before his looks were in, and in gear you gave him; left as he is ({when}).");
                    return;
                }
                Dress(hero, end, "raised in an older save, " + when);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: the look check failed ({when}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool WearsTroopOutfit(Hero hero)
        {
            var roster = MBObjectManager.Instance.GetObject<MBEquipmentRoster>(hero.StringId);
            if (roster?.AllEquipments == null) return false;
            Equipment battle = null, civilian = null;
            foreach (Equipment e in roster.AllEquipments)
            {
                if (e == null) continue;
                if (e.IsCivilian) { if (civilian == null) civilian = e; }
                else if (battle == null) battle = e;
            }
            return SameArmor(hero.BattleEquipment, battle) && SameArmor(hero.CivilianEquipment, civilian);
        }

        private static bool SameArmor(Equipment a, Equipment b)
        {
            if (a == null || b == null) return false;
            foreach (EquipmentIndex i in ArmorSlots)
            {
                if (a[i].Item?.StringId != b[i].Item?.StringId) return false;
            }
            return true;
        }

        internal static bool SoulToAltar(string where)
        {
            Hero hero = SotorServant.Find();
            if (hero == null || !hero.IsAlive)
            {
                SotorLog.Warn($"Servant interlude: no servant for the altar ({where}).");
                return false;
            }
            SotorServant.StandDown("the altar");
            string was = SotorMentorHeroes.StoryDeathOf;
            SotorMentorHeroes.StoryDeathOf = hero.StringId;
            try
            {
                KillCharacterAction.ApplyByExecution(hero, Hero.MainHero, true, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: his execution for the altar failed ({ex.GetType().Name}): {ex.Message}");
            }
            finally
            {
                SotorMentorHeroes.StoryDeathOf = was;
            }
            if (hero.IsAlive)
            {
                SotorLog.Warn($"Servant interlude: native refused to execute him for the altar ({where}); nothing given.");
                return false;
            }
            End(EndAltar, where);
            SotorLog.Info($"Servant interlude: his soul went to the altar ({where}); his Cairn Wraith sweeps at his broom from now on.");
            return true;
        }

        public static bool EndLeftForGood(string why)
        {
            Hero h = SotorServant.Find();
            if (h == null || !h.IsAlive || Over)
            {
                SotorLog.Warn($"Servant interlude: nobody to leave ({why}).");
                return false;
            }
            try
            {
                SotorServant.StandDown("he leaves");
                MobileParty party = h.PartyBelongedTo;
                if (party != null)
                {
                    if (party.LeaderHero == h && party != MobileParty.MainParty) party.RemovePartyLeader();
                    party.MemberRoster.AddToCounts(h.CharacterObject, -1);
                }
                if (h.IsPrisoner) EndCaptivityAction.ApplyByEscape(h);
                if (h.CurrentSettlement != null) LeaveSettlementAction.ApplyForCharacterOnly(h);
                if (h.HeroState != Hero.CharacterStates.Disabled) DisableHeroAction.Apply(h);
                if (h.Clan != null && h.Clan == Clan.PlayerClan) h.Clan = null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: his leaving did not finish ({why}; {ex.GetType().Name}): {ex.Message}");
            }
            End(EndLeft, why);
            SotorLog.Info($"Servant interlude: he left for good ({why}; {h.HeroState}, clan {h.Clan?.StringId ?? "-"}).");
            return true;
        }

        public static void End(int how, string why)
        {
            var b = B;
            if (b == null || Over) return;
            bool extra = Extra;
            Set(KEnd, how);
            string id = how == EndRisen ? "sotor_servant_log_risen" : how == EndAltar || how == EndLeft ? null : "sotor_servant_log_killed";
            if (id != null) Log(8, SotorText.GetObject(id), false);
            SotorServantFlame.MarkKeep();
            if (!extra)
            {
                SotorGravemootInvitation.InviteDueFromNow();
                Quest?.InterludeEnded();
            }
            b.RefreshQuest();
            SotorLog.Info($"Servant interlude: over ({how}, {why}){(extra ? ", an optional extra" : "; the Gravemoot's 7 days start now")}.");
        }

        public static bool EndRisenLich(string why, bool gemNow = true)
        {
            if (!RaiseHim(why, EndRisen)) return false;
            SotorServantCompanion.OnBound(why, gemNow);
            return true;
        }

        public static bool EndRaisedPlainAfterTrial(string why) => RaiseHim(why, EndRaisedPlain);

        public static bool EndToTheAltar(string why) => SoulToAltar(why);

        public static string Describe()
        {
            return $"interlude: road {Road}, end {Ending}, open {Open}, extra {Extra}, holds the invitation {HoldsInvitation}, ask due {AskDue}, "
                   + $"again {AskAgainDue}, log {Get(KLog)}, killed line {Get(KKilledLine)}, look {Get(KLook)}; {SotorServantFlame.Describe()}; {SotorServantTrial.Describe()}";
        }

        internal static void Forget(SotorMythicPathBehavior b)
        {
            if (b == null) return;

            foreach (string k in new[] { KRoad, KEnd, KLog, KKilledLine, KLook }) b.RemoveCounter(k);
            KillAsked = false;
            SotorServantTrial.Forget(b);
            SotorServantFlame.Forget(b);
            SotorServantCompanion.Forget(b);
        }

        internal static string Console(SotorMythicPathBehavior b, string cmd, string arg)
        {
            switch (cmd)
            {
                case "ask":
                {
                    if (b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen) return "Rise first (sotor.mythic_servant risen).";
                    if (Over) return "The interlude is over; sotor.mythic_servant interlude reset first. " + Describe();
                    b.SetFlag(SotorMythicPathBehavior.KAwake, true);
                    b.SetFlag(SotorMythicPathBehavior.KVisitorMet, true);

                    b.SetValue(SotorMythicPathBehavior.KVisitorUntil, 1);
                    Set(KRoad, 0);
                    Set(KLog, 0);
                    CheckJournal("the console");
                    b.RefreshQuest();
                    return "The ask on your next talk with him in the Sanctum. " + Describe();
                }
                case "interlude":
                    if (arg == "reset")
                    {
                        Forget(b);
                        b.RefreshQuest();
                        return "The interlude is forgotten (the servant, if raised, stays yours). " + Describe();
                    }
                    return Describe() + " Usage: sotor.mythic_servant interlude [reset]";
                case "flame":
                    switch (arg)
                    {
                        case "where":
                            return SotorServantFlame.Describe();
                        case "place":
                            if (!Open) return "The interlude is not open (sotor.mythic_servant ask, then talk to him). " + Describe();
                            GetHer();
                            return "\"I'll get her.\": " + SotorServantFlame.Describe();
                        case "take":
                            if (!Open) return "The interlude is not open. " + Describe();
                            if (Road < Fetching) GetHer();
                            SotorServantFlame.Take("the console");
                            return "Taken: " + SotorServantFlame.Describe();
                        case "free":
                            SotorServantFlame.BackToHerKeep("the console");
                            return "Released (taken before: she got away to another keep, unmarked until his line): " + SotorServantFlame.Describe();

                        case "fail":
                        {
                            if (!Open) return "The interlude is not open. " + Describe();
                            if (Road < Fetching) GetHer();
                            if (SotorServantFlame.Taken) return "She is taken already (sotor.mythic_servant flame free first). " + SotorServantFlame.Describe();
                            if (TaleWorlds.MountAndBlade.Mission.Current != null || TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.Current != null)
                                return "From the open campaign map, please (not in a mission or a settlement's menu).";
                            if (!SotorMythicPathBehavior.IsLich(Hero.MainHero)) return "You are no lich; her night would end in native capture.";
                            SotorLichDeath.ForceDeath("the console's lost night", SotorServantFlame.Keep?.Culture);
                            SotorServantFlame.MoveKeep("the console");
                            return "Dead on her night: the death scene, then the pool. " + SotorServantFlame.Describe();
                        }

                        case "move":
                            if (!Open) return "The interlude is not open. " + Describe();
                            if (Road < Fetching) GetHer();
                            SotorServantFlame.MoveKeep("the console");
                            return "Moved: " + SotorServantFlame.Describe();
                        default:
                            return "Usage: sotor.mythic_servant flame where|place|take|free|fail|move. " + SotorServantFlame.Describe();
                    }
                case "kill":
                {
                    if (!Open) return "The interlude is not open (sotor.mythic_servant ask). " + Describe();
                    bool ok = RaiseHim("the console");
                    Set(KKilledLine, 0);
                    return (ok ? "He is a skeleton lord of your clan, in your party; the interlude is over. " : "He could not be raised (see the log). ") + Describe();
                }
                default:
                    return null;
            }
        }
    }

    public class SotorServantInterludeBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ =>
            {
                SotorServantInterlude.CheckJournal("the session launched");
                SotorServantInterlude.CheckLook("the session launched");
                SotorServantFlame.Check("the session launched");
                SotorLog.Info("Servant interlude: " + SotorServantInterlude.Describe());
            });
            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, SotorServantFlame.AddMenuOptions);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, () =>
            {
                SotorServantInterlude.CheckJournal("the hour");
                SotorServantFlame.Check("the hour");
            });
            CampaignEvents.HeroPrisonerReleased.AddNonSerializedListener(this,
                (prisoner, party, faction, detail, notify) => SotorServantFlame.OnReleased(prisoner, party, detail));
        }

        public override void SyncData(IDataStore dataStore)
        {
        }
    }
}
