using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Core.ImageIdentifiers;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorCaliban
    {
        public const string Id = SotorMentorHeroes.CalibanId;

        public const string KHere = SotorServant.KCalibanHere;
        public const string KNamed = SotorServant.KCalibanNamed;
        public const string KMet = "clb_met";
        public const string KMeetSaid = "clb_meet";
        public const string KPicks = "clb_picks";
        public const string KLastKind = "clb_kind";
        public const string KLastMother = "clb_mother";
        public const string KBurst = "clb_burst";
        public const string KEarlierMess = "clb_earlier";
        public const string KClarity = "clb_clarity";
        public const string KTold = "clb_told";
        public const string KMeals = "clb_meals";
        public const string KFedAt = "clb_fed_at";
        public const string KRemains = "clb_remains";
        public const string KSweeps = "clb_sweeps";
        public const string KMortRemains = "clb_m_remains";
        public const string KLessons = "clb_lessons";
        public const string KRisenSaid = "clb_risen";
        public const string KGmSaid = "clb_gm";
        public const string KRot = "clb_rot";
        public const string KSoldier = "clb_soldier";
        public const string KLike = "clb_like";
        public const string KMortTeach = "clb_m_teach";
        public const string KSvName = "clb_sv_name";
        public const string KTw = "clb_tw_";
        public const string KForceTw = "clb_force";

        public static readonly string[] Scenes = { "reading", "rat", "moan", "measure", "notes" };

        private const int SweepAfterHours = 24;
        private const float ThreeWayChance = 0.2f, ThreeWayChanceMortAway = 0.5f;

        public static readonly string[] Lores = { SotorLores.DarkMagic, SotorLores.HighMagic };

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        internal static int Get(string key) => B?.Get(key) ?? 0;

        internal static void Set(string key, int value) => B?.SetValue(key, value);

        private static int Now => (int)CampaignTime.Now.ToHours;

        public static bool Met => Get(KMet) > 0;

        public static bool Named => true;
        public static bool Here => Get(KHere) > 0;
        public static int PicksOwed => Get(KPicks);
        public static int LessonsTaken => Get(KLessons);

        public static bool Told => Get(KTold) > 0 || Get(KMeals) > 0 || LessonsTaken > 0;

        public const string KAsked = "clb_asked";
        public const string KMagicSaid = "clb_magic";

        public static bool MagicSaid => Get(KMagicSaid) > 0 || Get(KMeals) > 0 || LessonsTaken > 0;

        public const string KBooksSaid = "clb_books";

        public static bool BooksSaid => Get(KBooksSaid) > 0 || MagicSaid;

        public const string KLucidSaid = "clb_lucid";

        public static bool LucidSaid => Get(KLucidSaid) > 0;

        internal static void MarkLucidSaid()
        {
            if (Get(KLucidSaid) > 0) return;
            Set(KLucidSaid, 1);
            SotorLog.Info("Caliban: his lucid line said, once ever; \"Who were the red ones?\" is his old answer from now on.");
        }

        public static void MarkBooksSaid(string how)
        {
            if (Get(KBooksSaid) > 0) return;
            Set(KBooksSaid, 1);
            SotorLog.Info($"Caliban: he has brought up his books ({how}); \"Tell me about the books.\" is open.");
        }

        public static void MarkMagicSaid()
        {
            if (Get(KMagicSaid) > 0) return;
            Set(KMagicSaid, 1);
            SotorLog.Info("Caliban: he has told you he knows Dark Magic and High Magic.");
        }

        public static bool Asked => Get(KAsked) > 0 || Get(KMeals) > 0 || LessonsTaken > 0;

        public static void MarkAsked()
        {
            if (Get(KAsked) > 0) return;
            Set(KAsked, 1);
            SotorLog.Info("Caliban: he has asked you for a lord outright; \"Feed a lord to Caliban\" is open.");
        }

        public static void MarkTold(string how)
        {
            if (Get(KTold) > 0) return;
            Set(KTold, 1);
            SotorLog.Info($"Caliban: you have heard he teaches ({how}); his feeding and his terms are open.");
        }

        public static bool Due
        {
            get
            {
                var b = B;
                if (b == null || b.Path != SotorPath.Lich || string.IsNullOrEmpty(b.SanctumId)) return false;
                return b.Step == SotorPathStep.Risen || (b.Step == SotorPathStep.Accepted && b.Stage >= SotorMythicPathBehavior.LichTomes);
            }
        }

        public static Hero Find() => Campaign.Current?.CampaignObjectManager?.Find<Hero>(Id);

        internal static void AfterGet(Hero hero)
        {
            ApplyName(hero);
            if (!Met) return;
            if (hero.HiddenInEncyclopedia) hero.HiddenInEncyclopedia = false;
            if (hero.CharacterObject != null) hero.CharacterObject.HiddenInEncyclopedia = false;
            if (!hero.HasMet) hero.SetHasMet();
        }

        internal static void ApplyName(Hero hero)
        {
            try
            {
                TextObject name = SotorText.GetObject(Named ? "sotor_caliban_name" : "sotor_caliban_name_thing");
                if (hero.Name != null && hero.Name.ToString() == name.ToString()) return;
                string was = hero.Name?.ToString();
                hero.SetName(name, name);
                SotorLog.Info($"Caliban: {Id} is now '{name}' (was '{was}').");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: his name could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void MarkPlaced()
        {
            if (B == null) return;
            if (Get(KHere) == 0)
            {
                Set(KHere, 1);
                SotorLog.Info("Caliban: he is in the Sanctum now (Mort's rv6/rv7, the servant's cage questions and the feeding open).");
            }
            if (Met) return;
            Set(KMet, 1);
            Hero hero = Find();
            if (hero == null) return;
            AfterGet(hero);
            SotorLog.Info($"Caliban: {Id} has been seen; his encyclopedia page is open.");
        }

        public static void Name(string why)
        {
            Set(KNamed, 1);
            Hero hero = Find();
            if (hero != null) ApplyName(hero);
            SotorLog.Info($"Caliban: named Caliban ({why}).");
        }

        public struct Lesson
        {
            public string Id;
            public bool IsLore;
            public string LoreId;
        }

        public static List<Lesson> Teachable()
        {
            var list = new List<Lesson>();
            foreach (string lore in Lores) list.AddRange(TeachableIn(lore));
            return list;
        }

        public static List<Lesson> TeachableIn(string lore)
        {
            var list = new List<Lesson>();
            try
            {
                Hero main = Hero.MainHero;
                var info = main?.GetExtendedInfo();
                if (info == null) return list;
                if (!info.HasLore(lore))
                {
                    list.Add(new Lesson { Id = lore, IsLore = true, LoreId = lore });
                    return list;
                }
                foreach (var t in AbilityFactory.GetTemplatesByLore(lore).OrderBy(t => t?.SpellTier ?? 0).ThenBy(t => t?.StringID, StringComparer.Ordinal))
                {
                    if (t?.StringID == null || info.HasSpell(t.StringID) || main.HasAbility(t.StringID)) continue;
                    list.Add(new Lesson { Id = t.StringID, IsLore = false, LoreId = lore });
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: his lessons could not be listed ({ex.GetType().Name}): {ex.Message}");
            }
            return list;
        }

        public static bool NothingLeft => Teachable().Count == 0;

        public static bool LessonOwed => PicksOwed > 0 && !NothingLeft;

        internal static void LessonsFade(string why)
        {
            if (PicksOwed <= 0) return;
            SotorLog.Info($"Caliban: {PicksOwed} lesson(s) of the meal faded ({why}).");
            Set(KPicks, 0);
        }

        public static bool OwnsLore(string lore) => Hero.MainHero?.GetExtendedInfo()?.HasLore(lore) == true;

        public static string SpellName(string spellId)
        {
            var t = AbilityFactory.GetTemplatesByLore(SotorLores.DarkMagic).Concat(AbilityFactory.GetTemplatesByLore(SotorLores.HighMagic))
                .FirstOrDefault(x => x?.StringID == spellId);
            return string.IsNullOrEmpty(t?.Name) ? spellId : t.Name;
        }

        internal static string PendingLine;
        internal static bool PendingLore;

        private const string LessonSound = "sotor_caliban_learn", LessonSoundFile = "sotor_caliban_learn.ogg";
        internal static bool PendingWhisper;

        internal static void WhisperNow()
        {
            if (!PendingWhisper) return;
            PendingWhisper = false;
            try { SotorSound.Play2DInSlot("caliban_whispers", LessonSound, LessonSoundFile, "SOTOR_Mythic"); }
            catch (Exception ex) { SotorLog.Warn($"Caliban: his lesson's sound failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal static bool Teach(Lesson l)
        {
            PendingLine = null;
            PendingLore = false;
            try
            {
                Hero main = Hero.MainHero;
                var info = main?.GetExtendedInfo();
                if (info == null || PicksOwed <= 0) return false;
                main.AddAttribute("AbilityUser");
                main.AddAttribute("SpellCaster");

                if (l.IsLore)
                {
                    info.AddLore(l.Id);
                    SOTOR.AbilitySystem.SotorLearnedBanner.Lore(l.Id);
                }
                else
                {
                    if (!info.HasSpell(l.Id))
                    {
                        info.AddSpell(l.Id);
                        SOTOR.AbilitySystem.SotorLearnedBanner.Spell(l.Id);
                    }
                    if (!main.HasAbility(l.Id)) main.AddAbility(l.Id);
                }
                Set(KPicks, Math.Max(0, PicksOwed - 1));
                Set(KLessons, LessonsTaken + 1);
                PendingLine = (l.IsLore ? "sotor_caliban_lore_" : "sotor_caliban_spell_") + l.Id;
                PendingLore = l.IsLore;

                PendingWhisper = true;

                if (PicksOwed > 0 && NothingLeft)
                {
                    SotorLog.Info($"Caliban: nothing left to teach; {PicksOwed} lesson(s) owed are dropped.");
                    Set(KPicks, 0);
                }
                SotorLog.Info($"Caliban: taught {(l.IsLore ? "the lore" : "the spell")} {l.Id} ({l.LoreId}); {PicksOwed} lesson(s) owed, {LessonsTaken} taken.");
                B?.RefreshQuest();
                return true;
            }
            catch (Exception ex)
            {
                PendingLine = null;
                SotorLog.Warn($"Caliban: the lesson failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private static List<string> _kit;

        public static List<string> CasterKit()
        {
            if (_kit != null) return new List<string>(_kit);
            var kit = new List<string>();
            foreach (string lore in new[] { SotorLores.LoreOfNecromancy, SotorLores.DarkMagic, SotorLores.HighMagic })
                foreach (var t in AbilityFactory.GetTemplatesByLore(lore))
                    if (t?.StringID != null && !kit.Contains(t.StringID)) kit.Add(t.StringID);
            foreach (string power in new[] { SotorNecromanticChampionHelper.AbilityId, SotorMythicPowers.BlastOfAgonyId, SotorArcaneConduitHelper.AbilityId })
                if (AbilityFactory.GetTemplate(power) != null && !kit.Contains(power)) kit.Add(power);
            _kit = kit;
            SotorLog.Info($"Caliban: casts {kit.Count} if he ever fights: [{string.Join(", ", kit)}].");
            return new List<string>(kit);
        }

        public const int KindLord = 1, KindLady = 2, KindMaid = 3;

        public static int LastKind => Math.Max(KindLord, Get(KLastKind));
        public static bool LastWasMother => Get(KLastMother) > 0;

        public static int KindOf(Hero h) => h == null || !h.IsFemale ? KindLord : NeverWed(h) ? KindMaid : KindLady;

        private static IEnumerable<Hero> LordsInCells()
        {
            var prisoners = MobileParty.MainParty?.PrisonRoster;
            if (prisoners == null) yield break;
            float comesOfAge = Campaign.Current?.Models?.AgeModel?.HeroComesOfAge ?? 18;
            foreach (TroopRosterElement e in prisoners.GetTroopRoster())
            {
                Hero h = e.Character?.HeroObject;
                if (h == null || !h.IsAlive || !h.IsPrisoner || h.Age < comesOfAge || !h.IsLord) continue;
                if (!h.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed)) continue;
                yield return h;
            }
        }

        public static bool IsUndead(Hero h) => h != null && SotorMythicGifts.IsUndeadCreature(h.CharacterObject);

        public static bool NeverWed(Hero h) => h != null && h.IsFemale && h.Spouse == null && (h.ExSpouses == null || h.ExSpouses.Count == 0)
                                              && (h.Children == null || h.Children.Count == 0) && !h.IsPregnant
                                              && !SotorDramalordCompat.Pregnant(h) && !SotorDramalordCompat.HasSpouse(h);

        internal static bool CanFeedInTalk()
        {
            if (!Due || !Here || !Told || !Asked) return false;
            if (!LordsInCells().Any(h => !IsUndead(h))) return false;
            MBTextManager.SetTextVariable("SOTOR_CLB_FEED_OPT", SotorText.GetObject(Named ? "sotor_caliban_feed_opt" : "sotor_caliban_feed_opt_thing"), false);
            return true;
        }

        internal static void ChooseLord()
        {
            try
            {
                var elements = new List<InquiryElement>();
                foreach (Hero h in LordsInCells())
                {
                    bool undead = IsUndead(h);
                    string hint = undead ? SotorText.Rendered(Named ? "sotor_caliban_hint_undead" : "sotor_caliban_hint_undead_thing")
                        : NeverWed(h) ? SotorText.Rendered(Named ? "sotor_caliban_hint_lady" : "sotor_caliban_hint_lady_thing") : "";
                    elements.Add(new InquiryElement(h, h.Name.ToString(), new CharacterImageIdentifier(CharacterCode.CreateFrom(h.CharacterObject)), !undead, hint));
                }
                if (elements.Count == 0) return;
                MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                    SotorText.Rendered("sotor_caliban_feed_title"), SotorText.Rendered("sotor_caliban_feed_text"),
                    elements, true, 1, 1, SotorText.Rendered("sotor_str_accept"), SotorText.Rendered("sotor_str_cancel"),
                    selected =>
                    {
                        if (selected != null && selected.Count > 0 && selected[0]?.Identifier is Hero h) SotorNextFrame.Run(() => Confirm(h));
                    },
                    null));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the feeding's picker failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Confirm(Hero lord)
        {
            try
            {
                if (lord == null || !lord.IsAlive || !lord.IsPrisoner) return;
                TextObject text = SotorText.GetObject(Named ? "sotor_caliban_feed_confirm" : "sotor_caliban_feed_confirm_thing");
                text.SetTextVariable("LORD_NAME", lord.Name);
                StringHelpers.SetCharacterProperties("LORD", lord.CharacterObject, text);
                InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered("sotor_caliban_feed_title"), text.ToString(), true, true,
                    SotorText.Rendered("sotor_str_accept"), SotorText.Rendered("sotor_str_cancel"),
                    () => SotorNextFrame.Run(() => Feed(lord, true)), () => SotorLog.Info("Caliban: the feeding called off at the confirm.")));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the feeding's confirm failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string ScreamMale = "sotor_scream_male", ScreamFemale = "sotor_scream_female";

        internal static bool Feed(Hero lord, bool inScene)
        {
            try
            {
                var party = MobileParty.MainParty;
                if (lord == null || party == null || !lord.IsAlive || !lord.IsPrisoner || lord.PartyBelongedToAsPrisoner != party.Party) return false;
                if (IsUndead(lord)) return false;
                int kind = KindOf(lord);
                string name = lord.Name.ToString(), id = lord.StringId;
                if (!inScene)
                {
                    try
                    {
                        SotorSound.Play2D(SotorDarkRite.FeedSound, SotorDarkRite.FeedSound + ".ogg", "SOTOR_Mythic");
                        string scream = lord.IsFemale ? ScreamFemale : ScreamMale;
                        SotorSound.Play2D(scream, scream + ".ogg", "SOTOR_Mythic");
                    }
                    catch (Exception ex) { SotorLog.Warn($"Caliban: the feeding's sounds failed ({ex.GetType().Name}): {ex.Message}"); }
                }

                var kit = lord.BattleEquipment?.Clone(false);
                KillCharacterAction.ApplyByExecution(lord, Hero.MainHero);
                if (lord.IsAlive)
                {
                    SotorLog.Warn($"Caliban: {name} is still alive after the execution (another mod kept him); nothing owed.");
                    return false;
                }
                SotorServantRoads.AddEstate(lord, kit);
                Meal(id, name, kind, false);
                Set(KLastMother, lord.Children != null && lord.Children.Count > 0 ? 1 : 0);
                SotorLog.Info($"Caliban: fed {name} ({id}), {(kind == KindMaid ? "a maid: three" : kind == KindLady ? "a lady: two" : "a lord: one")}; "
                              + $"{PicksOwed} lesson(s) owed, meal {Get(KMeals)}{(inScene ? "; the burst here" : "")}.");
                if (inScene) SotorCalibanSanctum.Current?.FeedBurst();
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the feeding failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        internal static void Meal(string lordId, string lordName, int kind, bool burst)
        {

            Set(KPicks, Math.Max(KindLord, Math.Min(KindMaid, kind)));
            Set(KLastKind, kind);

            int was = Get(KRemains);
            Set(KEarlierMess, was == 1 || (was == 2 && Now < Get(KFedAt) + SweepAfterHours) ? 1 : 0);
            Set(KBurst, burst ? 1 : 0);
            Set(KMeals, Get(KMeals) + 1);
            Set(KFedAt, Now);
            Set(KRemains, 1);
            SotorCalibanBehavior.Current?.SetLord(lordId, lordName);
            B?.RefreshQuest();
        }

        internal static bool SetLordName()
        {
            MBTextManager.SetTextVariable("LORD_NAME", LastLordName());

            try
            {
                Hero h = LastLord();
                if (h?.CharacterObject != null) StringHelpers.SetCharacterProperties("LORD", h.CharacterObject);
            }
            catch { }
            return true;
        }

        public static Hero LastLord()
        {
            var behavior = SotorCalibanBehavior.Current;
            return string.IsNullOrEmpty(behavior?.LordId) ? null : Campaign.Current?.CampaignObjectManager?.Find<Hero>(behavior.LordId);
        }

        internal static TextObject LastLordName()
        {
            var behavior = SotorCalibanBehavior.Current;
            Hero h = string.IsNullOrEmpty(behavior?.LordId) ? null : Campaign.Current?.CampaignObjectManager?.Find<Hero>(behavior.LordId);
            if (h?.Name != null) return h.Name;
            return new TextObject("{=!}" + (behavior?.LordName ?? ""));
        }

        public enum Remains { None, Mess, Sweeping }

        private sealed class Plan
        {
            public Mission Mission;
            public Remains Remains;
            public string ThreeWay;
            public bool SweepSaid;
            public bool Burst;
        }

        private static Plan _plan;

        private static Plan Today
        {
            get
            {
                Mission m = Mission.Current;
                if (m == null) return null;
                if (_plan != null && _plan.Mission == m) return _plan;
                if (m.GetMissionBehavior<SotorCalibanSanctum>() == null || SotorMythicBaseMission.PreviewNow || !Due) return null;
                _plan = MakePlan(m);
                return _plan;
            }
        }

        private static Plan MakePlan(Mission m)
        {
            var p = new Plan { Mission = m };
            try
            {
                int r = Get(KRemains);

                if (Get(KBurst) > 0 && SotorCalibanSanctum.SpotIn(m))
                {
                    Set(KBurst, 0);
                    p.Burst = true;
                    p.Remains = Get(KEarlierMess) > 0 ? Remains.Mess : Remains.None;
                    Set(KRemains, 2);
                    SotorLog.Info($"Caliban: this visit opens on the meal bursting before his cage{(p.Remains == Remains.Mess ? ", the last one's remains still lying" : "")}.");
                    return p;
                }
                if (r == 1)
                {
                    p.Remains = Remains.Mess;
                    Set(KRemains, 2);
                }
                else if (r == 2)
                {
                    if (Now >= Get(KFedAt) + SweepAfterHours)
                    {
                        p.Remains = Remains.Sweeping;
                        Set(KRemains, 0);
                        Set(KSweeps, Get(KSweeps) + 1);
                    }
                    else p.Remains = Remains.Mess;
                }
                if (p.Remains == Remains.None && SotorCalibanSanctum.SpotIn(m)) p.ThreeWay = RollThreeWay();
                SotorLog.Info($"Caliban: this visit's remains {p.Remains}, three way at the cage {p.ThreeWay ?? "none"}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the visit's plan failed ({ex.GetType().Name}): {ex.Message}");
            }
            return p;
        }

        private static bool MortAway(SotorMythicPathBehavior b) => !b.LichHereInSanctum || b.LichInRitualRoom;

        private static bool MortSceneDue(SotorMythicPathBehavior b)
        {
            if (b.Get(SotorMythicPathBehavior.KIntroOwed) != 0) return true;
            if (SotorLichDialogs.BookClubVisitor != null || SotorMythicBaseMission.VisitorStillHere) return true;
            if (b.Get(SotorMythicPathBehavior.KLichDied) > 0) return true;
            if (b.Step == SotorPathStep.Risen && b.Get(SotorMythicPathBehavior.KAwake) == 0) return true;
            if (b.Step == SotorPathStep.Accepted && (b.PhylRevealDue || b.PhylListDue)) return true;
            if (b.Step == SotorPathStep.Accepted && b.Stage == SotorMythicPathBehavior.LichSpouse && b.PhylacteryFinished
                && b.Get(SotorMythicPathBehavior.KSpouseGiven) == 0) return true;
            if (b.Step == SotorPathStep.Risen && b.Get(SotorMythicPathBehavior.KVisitorMet) > 0 && b.Get(SotorMythicPathBehavior.KGravemootDone) == 0
                && b.Get(SotorGravemootInvitation.KInvite) == 0 && Now >= b.Get(SotorGravemootInvitation.KInviteDue)) return true;
            return false;
        }

        private static string RollThreeWay()
        {
            var b = B;
            if (b == null) return null;
            int forced = Get(KForceTw);
            if (forced > 0 && forced <= Scenes.Length)
            {
                Set(KForceTw, 0);
                return Scenes[forced - 1];
            }
            if (LessonsTaken <= 0 || MortSceneDue(b)) return null;

            if (SotorServantInterlude.Over) return null;
            bool away = MortAway(b);
            var left = Scenes.Where(n => Get(KTw + n) == 0 && (n != "moan" || away)).ToList();
            if (left.Count == 0) return null;
            if (MBRandom.RandomFloat >= (away ? ThreeWayChanceMortAway : ThreeWayChance)) return null;
            if (away && left.Contains("moan")) return "moan";
            return left[MBRandom.RandomInt(left.Count)];
        }

        public static bool MessToday => Today?.Remains == Remains.Mess;
        public static bool BurstToday => Today?.Burst == true;
        public static bool SweepingToday => Today?.Remains == Remains.Sweeping;
        public static string ThreeWayToday => Today?.ThreeWay;

        public static bool ServantSweepsAtCage => SweepingToday;

        internal static void CancelThreeWay(string why)
        {
            var p = Today;
            if (p?.ThreeWay == null) return;
            SotorLog.Info($"Caliban: no three way at the cage this visit ({why}).");
            p.ThreeWay = null;
        }

        internal static void ThreeWayPlayed(string scene)
        {
            Set(KTw + scene, 1);
            var p = Today;
            if (p != null) p.ThreeWay = null;
            SotorLog.Info($"Caliban: the three way at the cage '{scene}' played.");
        }

        internal static bool SweepLineDue => SweepingToday && Today?.SweepSaid == false;

        internal static void SweepSaid()
        {
            var p = Today;
            if (p != null) p.SweepSaid = true;
        }

        internal static bool MortRemainsDue => MessToday && Get(KMortRemains) != Get(KMeals);

        internal static void MortRemainsSaid() => Set(KMortRemains, Get(KMeals));

        public static string Describe()
        {
            Hero hero = Find();
            var b = SotorCalibanBehavior.Current;
            return $"caliban: {(hero == null ? "no hero yet" : $"'{hero.Name}', {hero.HeroState}")}; due {Due}, here {Get(KHere)}, met {Get(KMet)}, "
                   + $"named {Get(KNamed)}, meet said {Get(KMeetSaid)}, told he teaches {Told}; lessons owed {PicksOwed} (last meal kind {LastKind}, burst {Get(KBurst)}), taken {LessonsTaken}, "
                   + $"left to teach {Teachable().Count}; meals {Get(KMeals)} (last {b?.LordName ?? "-"} at hour {Get(KFedAt)}), remains {Get(KRemains)}, "
                   + $"sweeps {Get(KSweeps)}; three ways played {string.Join(",", Scenes.Where(n => Get(KTw + n) > 0))}";
        }
    }

    public static class SotorCalibanConsole
    {
        [TaleWorlds.Library.CommandLineFunctionality.CommandLineArgumentFunction("mythic_caliban", "sotor")]
        public static string Run(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var b = SotorMythicPathBehavior.Current;
            if (b == null) return "Load a campaign first.";
            string cmd = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            string arg = args != null && args.Count > 1 ? string.Join(" ", args.Skip(1)).ToLowerInvariant() : "";
            try
            {
                switch (cmd)
                {
                    case "meet":
                        if (b.Path != SotorPath.Lich || string.IsNullOrEmpty(b.SanctumId))
                            return "Claim a Sanctum on the lich's path first (stand in a hideout: sotor.mythic_servant won).";
                        if (b.Step == SotorPathStep.Accepted && b.Stage < SotorMythicPathBehavior.LichTomes) b.DebugSetStage(SotorMythicPathBehavior.LichTomes);
                        SotorCaliban.Set(SotorCaliban.KMeetSaid, 0);
                        SotorMentorHeroes.Caliban(true);
                        return "His first sight on your next Sanctum visit (click him in his cage). " + SotorCaliban.Describe();
                    case "feed":
                    {
                        if (arg == "test" || arg == "testlady" || arg == "testmaid")
                        {
                            int kind = arg == "testmaid" ? SotorCaliban.KindMaid : arg == "testlady" ? SotorCaliban.KindLady : SotorCaliban.KindLord;
                            SotorCaliban.Meal("", "Baron Testwick", kind, false);
                            return "A pretend meal. " + SotorCaliban.Describe();
                        }
                        if (arg == "burst")
                        {
                            if (SotorCaliban.LastLord() == null) return "No lord has been fed yet (his burst needs the last one's body).";
                            SotorCaliban.Set(SotorCaliban.KBurst, 1);
                            return $"{SotorCaliban.LastLord().Name} bursts before his cage on your next Sanctum visit.";
                        }
                        Hero lord = MobileParty.MainParty?.PrisonRoster?.GetTroopRoster().Select(e => e.Character?.HeroObject)
                            .FirstOrDefault(h => h != null && h.IsAlive && (h.StringId.ToLowerInvariant() == arg || h.Name.ToString().ToLowerInvariant().Contains(arg)));
                        if (lord == null || string.IsNullOrEmpty(arg)) return "Usage: sotor.mythic_caliban feed <a lord prisoner's name>|test|testlady|testmaid|burst";
                        return SotorCaliban.Feed(lord, false) ? "Fed. " + SotorCaliban.Describe() : "He would not eat that one (undead, or not your prisoner).";
                    }
                    case "untold":

                        SotorCaliban.Set(SotorCaliban.KTold, 0);
                        SotorCaliban.Set(SotorCaliban.KAsked, 0);
                        SotorCaliban.Set(SotorCaliban.KMagicSaid, 0);
                        SotorCaliban.Set(SotorCaliban.KBooksSaid, 0);
                        return "Untold: ask the servant \"What about other lores?\", then \"What beast?\". (A save that fed him still counts as told.)";
                    case "picks":
                        if (!int.TryParse(arg, out int n) || n < 0) return "Usage: sotor.mythic_caliban picks <n>";
                        SotorCaliban.Set(SotorCaliban.KPicks, n);
                        return "Picks owed: " + n + ".";
                    case "name":
                        if (arg == "thing") SotorCaliban.Set(SotorCaliban.KNamed, 0);
                        else SotorCaliban.Name("the console");
                        Hero hero = SotorCaliban.Find();
                        if (hero != null) SotorCaliban.ApplyName(hero);
                        return "Named: " + (hero?.Name?.ToString() ?? "(no hero yet)");
                    case "remains":
                        if (arg == "mess") SotorCaliban.Set(SotorCaliban.KRemains, 1);
                        else if (arg == "sweep")
                        {
                            SotorCaliban.Set(SotorCaliban.KRemains, 2);
                            SotorCaliban.Set(SotorCaliban.KFedAt, (int)CampaignTime.Now.ToHours - 25);
                        }
                        else if (arg == "clean") SotorCaliban.Set(SotorCaliban.KRemains, 0);
                        else return "Usage: sotor.mythic_caliban remains mess|sweep|clean";
                        if (SotorCaliban.Get(SotorCaliban.KMeals) == 0) SotorCaliban.Set(SotorCaliban.KMeals, 1);
                        return "Remains on the next visit: " + arg + ".";
                    case "tw":
                    {
                        int i = Array.IndexOf(SotorCaliban.Scenes, arg);
                        if (i < 0) return "Usage: sotor.mythic_caliban tw reading|rat|moan|measure|notes";
                        SotorCaliban.Set(SotorCaliban.KTw + arg, 0);
                        SotorCaliban.Set(SotorCaliban.KForceTw, i + 1);
                        SotorCaliban.Set(SotorCaliban.KRemains, 0);
                        if (SotorCaliban.LessonsTaken == 0) SotorCaliban.Set(SotorCaliban.KLessons, 1);
                        return "The " + arg + " at the cage on your next visit: click the servant or him once the servant is by the cage.";
                    }
                    case "replay":
                        foreach (string k in new[] { SotorCaliban.KMeetSaid, SotorCaliban.KRisenSaid, SotorCaliban.KGmSaid, SotorCaliban.KSvName, SotorCaliban.KMortRemains })
                            b.RemoveCounter(k);
                        foreach (string s in SotorCaliban.Scenes) b.RemoveCounter(SotorCaliban.KTw + s);
                        return "His once-only lines and the three ways will play again.";
                    case "reset":
                        foreach (var kv in b.CountersStartingWith("clb_").ToList()) b.RemoveCounter(kv.Key);
                        SotorCalibanBehavior.Current?.SetLord("", "");
                        SotorCaliban.PendingLine = null;
                        Hero h2 = SotorCaliban.Find();
                        if (h2 != null) SotorCaliban.ApplyName(h2);
                        return "His record is forgotten. " + SotorCaliban.Describe();
                    default:
                        return SotorCaliban.Describe() + ". Commands: status, meet, feed <name>|test|testlady, picks <n>, name [thing], "
                               + "remains mess|sweep|clean, tw reading|rat|moan|measure|notes, replay, reset.";
                }
            }
            catch (Exception ex)
            {
                return $"Failed: {ex.GetType().Name}: {ex.Message}";
            }
        }
    }

    public class SotorCalibanBehavior : CampaignBehaviorBase
    {
        public static SotorCalibanBehavior Current => Campaign.Current?.GetCampaignBehavior<SotorCalibanBehavior>();

        private string _lordId = "", _lordName = "";

        public string LordId => _lordId;
        public string LordName => _lordName;

        internal void SetLord(string id, string name)
        {
            _lordId = id ?? "";
            _lordName = name ?? "";
        }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.ConversationEnded.AddNonSerializedListener(this, agents => SotorCalibanDialogs.OnTalkEnded());
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_caliban_lord_id", ref _lordId);
            dataStore.SyncData("sotor_caliban_lord_name", ref _lordName);
            if (_lordId == null) _lordId = "";
            if (_lordName == null) _lordName = "";
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            try
            {
                SotorCalibanDialogs.Add(starter);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: his talks could not be added ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info("Caliban: " + SotorCaliban.Describe());
        }

    }
}
