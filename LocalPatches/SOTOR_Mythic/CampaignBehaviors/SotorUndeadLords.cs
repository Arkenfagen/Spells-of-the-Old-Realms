using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Helpers;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.LogEntries;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;
using TaleWorlds.SaveSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorUndeadLordsBehavior : CampaignBehaviorBase
    {
        public const string RaceId = "sotor_undead";

        private List<string> _undead = new List<string>();
        private static HashSet<string> _set = new HashSet<string>();

        public static SotorUndeadLordsBehavior Current => Campaign.Current?.GetCampaignBehavior<SotorUndeadLordsBehavior>();

        public override void RegisterEvents()
        {

            _set = new HashSet<string>(_undead);
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.CanHeroDieEvent.AddNonSerializedListener(this, CanHeroDie);
            CampaignEvents.BeforeHeroKilledEvent.AddNonSerializedListener(this, OnBeforeHeroKilled);
            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, OnHeroKilled);
        }

        private readonly Dictionary<string, TextObject> _pageBeforeDeath = new Dictionary<string, TextObject>();

        private void OnBeforeHeroKilled(Hero victim, Hero killer, KillCharacterAction.KillCharacterActionDetail detail, bool showNotification)
        {
            if (IsUndead(victim)) _pageBeforeDeath[victim.StringId] = victim.EncyclopediaText;
        }

        private void OnHeroKilled(Hero victim, Hero killer, KillCharacterAction.KillCharacterActionDetail detail, bool showNotification)
        {
            if (victim == null || !_pageBeforeDeath.TryGetValue(victim.StringId, out TextObject before)) return;
            _pageBeforeDeath.Remove(victim.StringId);
            if (TextObject.IsNullOrEmpty(before)) return;
            try
            {
                var line = SotorText.GetObject("sotor_undead_final_death");
                line.SetTextVariable("OBITUARY", before);
                StringHelpers.SetCharacterProperties("CHARACTER", victim.CharacterObject, line);
                line.SetTextVariable("YEAR", CampaignTime.Now.GetYear.ToString());
                victim.EncyclopediaText = line;
                SotorLog.Info($"Undead lords: {victim.Name} ({victim.StringId}) died a final death ({detail}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: the final-death line failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_undead_lords", ref _undead);
            if (_undead == null) _undead = new List<string>();
            _set = new HashSet<string>(_undead);
        }

        public static bool IsUndead(Hero hero) => hero != null && _set.Contains(hero.StringId);

        public static bool IsUndeadAgent(Agent agent) => agent != null && IsUndead((agent.Character as CharacterObject)?.HeroObject);

        public const string VampireRaceId = "sotor_vampire";
        private static int _undeadRace = -2;
        private static int _vampireRace = -2;

        public static bool IsBarren(Hero hero)
        {
            if (hero?.CharacterObject == null) return false;
            if (IsUndead(hero)) return true;
            if (_undeadRace == -2) _undeadRace = RaceIndexOf(RaceId);
            if (_vampireRace == -2) _vampireRace = RaceIndexOf(VampireRaceId);
            int race = hero.CharacterObject.Race;
            return (race == _undeadRace && race >= 0) || (race == _vampireRace && race >= 0);
        }

        public static bool HasSkeletonRace(Agent agent)
        {
            if (agent?.Character == null) return false;
            if (_undeadRace == -2) _undeadRace = RaceIndexOf(RaceId);
            return _undeadRace > 0 && agent.Character.Race == _undeadRace;
        }

        private static int RaceIndexOf(string id)
        {
            try { return TaleWorlds.Core.FaceGen.GetRaceOrDefault(id); }
            catch { return -1; }
        }

        public static int RaceIndex()
        {
            try
            {
                return TaleWorlds.Core.FaceGen.GetRaceOrDefault(RaceId);
            }
            catch
            {
                return -1;
            }
        }

        internal static void GiveUndeadBody(Hero hero, int race)
        {
            if (hero?.CharacterObject == null) return;
            if (race >= 0 && hero.CharacterObject.Race != race) hero.CharacterObject.Race = race;
            AgeUp(hero);
        }

        private static float _adultBodyAge = -1f;

        internal static float AdultBodyAge()
        {
            if (_adultBodyAge > 0f) return _adultBodyAge;
            int comesOfAge = Campaign.Current?.Models?.AgeModel?.HeroComesOfAge ?? 18;
            float found = 20f;
            try
            {
                for (float a = comesOfAge; a <= 40f; a += 0.25f)
                {
                    if (TaleWorlds.Core.FaceGen.GetMaturityTypeWithAge(a) >= TaleWorlds.Core.BodyMeshMaturityType.Adult)
                    {
                        found = a + 0.25f;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: the engine's adult age could not be read ({ex.GetType().Name}); {found} is used.");
            }
            _adultBodyAge = found;
            SotorLog.Info($"Undead lords: the adult body starts at {found:0.00} (native's coming of age {comesOfAge}).");
            return found;
        }

        internal static void AgeUp(Hero hero)
        {
            if (hero == null) return;
            try
            {
                int comesOfAge = Campaign.Current?.Models?.AgeModel?.HeroComesOfAge ?? 18;
                float adult = Math.Max(comesOfAge, AdultBodyAge());
                if (hero.Age >= adult) return;
                float was = hero.Age;
                hero.SetBirthDay(CampaignTime.DaysFromNow(-(adult * CampaignTime.DaysInYear + 1f)));

                if (was < comesOfAge && hero.IsAlive && hero.HeroState == Hero.CharacterStates.Active)
                    CampaignEventDispatcher.Instance.OnHeroComesOfAge(hero);
                SotorLog.Info($"Undead lords: {hero.Name} ({hero.StringId}) was {was:0.0} and is now {hero.Age:0.0}; the undead race has no young body.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: aging up {hero.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {

            SotorNoOwnClanBloodFeud.ClearOwnFeud();
            int race = RaceIndex();
            if (race < 0)
            {
                if (_undead.Count > 0) SotorLog.Warn($"Undead lords: race {RaceId} is missing; {_undead.Count} raised lord(s) stay as they are.");
                return;
            }
            int applied = 0;
            foreach (string id in _undead)
            {
                Hero hero = Hero.FindFirst(h => h.StringId == id);
                if (hero?.CharacterObject == null || !hero.IsAlive) continue;
                if (hero.CharacterObject.Race != race)
                {
                    hero.CharacterObject.Race = race;
                    applied++;
                }
                AgeUp(hero);

                if (hero.IsWanderer || (hero.CompanionOf != null && hero.Template == null))
                {
                    JoinYourClan(hero);
                    SotorLog.Info($"Undead lords: {hero.Name} ({hero.StringId}) moved from companion to lord of your clan.");
                }

                if (hero.IsPregnant)
                {
                    EndPregnancy(hero);
                    SotorLog.Info($"Undead lords: {hero.Name} ({hero.StringId}) is no longer pregnant.");
                }
            }
            if (_undead.Count > 0) SotorLog.Info($"Undead lords: {_undead.Count} raised lord(s), race {RaceId} = {race}, re-applied to {applied}.");
        }

        private void CanHeroDie(Hero hero, KillCharacterAction.KillCharacterActionDetail causeOfDeath, ref bool result)
        {
            if (result && causeOfDeath == KillCharacterAction.KillCharacterActionDetail.DiedOfOldAge && IsUndead(hero)) result = false;
        }

        private static readonly FieldInfo SkillsField = AccessTools.Field(typeof(Hero), "_heroSkills");
        private static readonly FieldInfo TraitsField = AccessTools.Field(typeof(Hero), "_heroTraits");
        private static readonly FieldInfo PerksField = AccessTools.Field(typeof(Hero), "_heroPerks");
        private static readonly FieldInfo AttributesField = AccessTools.Field(typeof(Hero), "_characterAttributes");
        private static readonly FieldInfo DeveloperField = AccessTools.Field(typeof(Hero), "_heroDeveloper");
        private static readonly PropertyInfo BattleGear = AccessTools.Property(typeof(Hero), "_battleEquipment");
        private static readonly PropertyInfo CivilianGear = AccessTools.Property(typeof(Hero), "_civilianEquipment");
        private static readonly PropertyInfo StealthGear = AccessTools.Property(typeof(Hero), "_stealthEquipment");

        private static bool CanHold => SkillsField != null && TraitsField != null && PerksField != null && AttributesField != null
                                       && DeveloperField != null && BattleGear != null && CivilianGear != null && StealthGear != null;

        private sealed class Remains
        {
            public object Skills, Traits, Perks, Attributes, Developer;
            public Equipment Battle, Civilian, Stealth;
            public CharacterObject[] Volunteers;
            public readonly Dictionary<CharacterAttribute, int> AttributeValues = new Dictionary<CharacterAttribute, int>();
            public readonly Dictionary<Hero, int> Relations = new Dictionary<Hero, int>();
            public Hero Father, Mother;
            public readonly List<Hero> Children = new List<Hero>();
        }

        private static Remains Keep(Hero hero)
        {
            var r = new Remains
            {
                Skills = SkillsField.GetValue(hero),
                Traits = TraitsField.GetValue(hero),
                Perks = PerksField.GetValue(hero),
                Attributes = AttributesField.GetValue(hero),
                Developer = DeveloperField.GetValue(hero),
                Battle = BattleGear.GetValue(hero) as Equipment,
                Civilian = CivilianGear.GetValue(hero) as Equipment,
                Stealth = StealthGear.GetValue(hero) as Equipment,
                Volunteers = hero.VolunteerTypes,
            };
            foreach (CharacterAttribute attribute in Attributes.All) r.AttributeValues[attribute] = hero.GetAttributeValue(attribute);
            try
            {
                foreach (Hero other in Hero.AllAliveHeroes) KeepRelation(r, hero, other);
                foreach (Hero other in Hero.DeadOrDisabledHeroes) KeepRelation(r, hero, other);
                r.Father = hero.Father;
                r.Mother = hero.Mother;
                foreach (Hero child in hero.Children) if (child != null) r.Children.Add(child);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: {hero.StringId}'s relations could not be kept ({ex.GetType().Name}): {ex.Message}");
            }
            return r;
        }

        private static void KeepRelation(Remains r, Hero hero, Hero other)
        {
            if (other == null || other == hero || other == Hero.MainHero) return;
            int value = CharacterRelationManager.GetHeroRelation(hero, other);
            if (value != 0) r.Relations[other] = value;
        }

        private static void RestoreTies(Hero hero, Remains r)
        {
            try
            {
                int relations = 0, kin = 0;
                foreach (var kv in r.Relations)
                {
                    if (kv.Key == null || CharacterRelationManager.GetHeroRelation(hero, kv.Key) == kv.Value) continue;
                    CharacterRelationManager.SetHeroRelation(hero, kv.Key, kv.Value);
                    relations++;
                }
                if (hero.Father == null && r.Father != null) { hero.Father = r.Father; kin++; }
                if (hero.Mother == null && r.Mother != null) { hero.Mother = r.Mother; kin++; }
                foreach (Hero child in r.Children)
                {
                    if (hero.Children.Contains(child)) continue;
                    if (hero.IsFemale) { if (child.Mother == null) child.Mother = hero; }
                    else if (child.Father == null) child.Father = hero;
                    if (!hero.Children.Contains(child)) hero.Children.Add(child);
                    kin++;
                }
                if (relations > 0 || kin > 0)
                    SotorLog.Info($"Undead lords: {hero.Name} ({hero.StringId}) had lost {relations} relation(s) and {kin} family link(s) in death; put back.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: {hero.StringId}'s relations could not be put back ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Restore(Hero hero, Remains r)
        {
            SkillsField.SetValue(hero, r.Skills);
            TraitsField.SetValue(hero, r.Traits);
            PerksField.SetValue(hero, r.Perks);
            AttributesField.SetValue(hero, r.Attributes);
            DeveloperField.SetValue(hero, r.Developer);
            if (r.Attributes is PropertyOwner<CharacterAttribute> attributes)
            {
                foreach (var kv in r.AttributeValues) attributes.SetPropertyValue(kv.Key, kv.Value);
            }
            BattleGear.SetValue(hero, r.Battle);
            CivilianGear.SetValue(hero, r.Civilian);
            StealthGear.SetValue(hero, r.Stealth);
            hero.VolunteerTypes = r.Volunteers ?? new CharacterObject[6];
            hero.AddDeathMark(null, KillCharacterAction.KillCharacterActionDetail.None);
            RestoreTies(hero, r);
        }

        internal bool CheatRaise(Hero hero)
        {
            int race = RaceIndex();
            if (hero?.CharacterObject == null || !hero.IsAlive || race <= 0) return false;
            EndPregnancy(hero);
            GiveUndeadBody(hero, race);
            if (!_set.Contains(hero.StringId))
            {
                _undead.Add(hero.StringId);
                _set.Add(hero.StringId);
            }
            SotorLog.Info($"Undead lords: {hero.Name} ({hero.StringId}) given the {RaceId} body by the test cheat (race {race}).");
            return true;
        }

        public bool Raise(Hero lord, string where)
        {
            var party = MobileParty.MainParty;
            int race = RaceIndex();
            if (lord == null || party == null || !lord.IsAlive || lord.PartyBelongedToAsPrisoner != party.Party || race < 0 || !CanHold
                || !lord.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
            {
                SotorLog.Warn($"Undead lords: cannot raise {lord?.StringId} at {where} (race {race}, fields {(CanHold ? "ok" : "MISSING")}).");
                return false;
            }
            string name = lord.Name.ToString();
            string oldClan = lord.Clan?.StringId;

            EndPregnancy(lord);
            Remains remains = Keep(lord);
            KillCharacterAction.ApplyByExecution(lord, Hero.MainHero);
            if (lord.IsAlive)
            {
                SotorLog.Info($"Undead lords: native refused to execute {name} ({lord.StringId}) at {where}; nothing raised.");
                return false;
            }

            Restore(lord, remains);
            lord.ChangeState(Hero.CharacterStates.Active);
            JoinYourClan(lord);
            GiveUndeadBody(lord, race);
            AddHeroToPartyAction.Apply(lord, party, false);
            Remember(lord);

            if (!_set.Contains(lord.StringId))
            {
                _undead.Add(lord.StringId);
                _set.Add(lord.StringId);
            }
            SotorLog.Info($"Undead lords: {name} ({lord.StringId}, of {oldClan}) executed and raised at {where} as {RaceId} ({race}); now a lord of your clan.");
            return true;
        }

        public bool RaiseHidden(Hero lord, string where)
        {
            var party = MobileParty.MainParty;
            int race = RaceIndex();
            if (lord == null || party == null || !lord.IsAlive || lord.PartyBelongedToAsPrisoner != party.Party || race < 0 || !CanHold
                || !lord.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
            {
                SotorLog.Warn($"Undead lords: cannot hold {lord?.StringId} at {where} (race {race}, fields {(CanHold ? "ok" : "MISSING")}).");
                return false;
            }
            string name = lord.Name.ToString();
            EndPregnancy(lord);
            Remains remains = Keep(lord);
            KillCharacterAction.ApplyByExecution(lord, Hero.MainHero);
            if (lord.IsAlive)
            {
                SotorLog.Info($"Undead lords: native refused to execute {name} ({lord.StringId}) at {where}; nothing held.");
                return false;
            }
            Restore(lord, remains);
            if (!_set.Contains(lord.StringId))
            {
                _undead.Add(lord.StringId);
                _set.Add(lord.StringId);
            }
            SotorLog.Info($"Undead lords: {name} ({lord.StringId}) executed at {where}; dead and human until the Ancient Lich gives him back.");
            return true;
        }

        public bool RiseHeld(Hero lord)
        {
            if (lord == null || !lord.IsDead) return false;
            try
            {
                lord.ChangeState(Hero.CharacterStates.Disabled);
                int race = RaceIndex();
                GiveUndeadBody(lord, race);
                Remember(lord, SotorMentorHeroes.Lich());
                SotorLog.Info($"Undead lords: {lord.Name} ({lord.StringId}) rises in the graveyard, still of {lord.Clan?.StringId}.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: raising {lord.StringId} in the graveyard failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        public bool Reveal(Hero lord, bool remember = true)
        {
            var party = MobileParty.MainParty;
            if (lord == null || party == null || !(lord.IsDead || lord.HeroState == Hero.CharacterStates.Disabled)) return false;
            try
            {
                lord.ChangeState(Hero.CharacterStates.Active);
                JoinYourClan(lord);
                int race = RaceIndex();
                GiveUndeadBody(lord, race);
                AddHeroToPartyAction.Apply(lord, party, false);

                if (remember) Remember(lord, SotorMentorHeroes.Lich());
                SotorLog.Info($"Undead lords: {lord.Name} ({lord.StringId}) is back from the grave; now a lord of your clan.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: bringing back {lord.StringId} failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        public bool RaiseMember(Hero hero, string where, Hero raiser = null)
        {
            var party = MobileParty.MainParty;
            int race = RaceIndex();
            if (hero == null || party == null || !hero.IsAlive || hero.PartyBelongedTo != party || race < 0 || !CanHold
                || !hero.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
            {
                SotorLog.Warn($"Undead lords: cannot raise the party member {hero?.StringId} at {where} (race {race}, fields {(CanHold ? "ok" : "MISSING")}).");
                return false;
            }
            string name = hero.Name.ToString();
            EndPregnancy(hero);
            Remains remains = Keep(hero);
            KillCharacterAction.ApplyByExecution(hero, Hero.MainHero, true, false);
            if (hero.IsAlive)
            {
                SotorLog.Info($"Undead lords: native refused to execute {name} ({hero.StringId}) at {where}; nothing raised.");
                return false;
            }
            Restore(hero, remains);
            hero.ChangeState(Hero.CharacterStates.Active);
            JoinYourClan(hero);
            GiveUndeadBody(hero, race);
            if (hero.PartyBelongedTo != party) AddHeroToPartyAction.Apply(hero, party, false);
            Remember(hero, raiser);
            if (!_set.Contains(hero.StringId))
            {
                _undead.Add(hero.StringId);
                _set.Add(hero.StringId);
            }
            SotorLog.Info($"Undead lords: {name} ({hero.StringId}) executed and raised at {where}; now an undead lord of your clan.");
            return true;
        }

        public bool RaiseServant(Hero hero, string where, Hero raiser)
        {
            var party = MobileParty.MainParty;
            int race = RaceIndex();
            if (hero == null || party == null || !hero.IsAlive || hero.IsPrisoner || hero.PartyBelongedTo != null || race < 0 || !CanHold
                || (hero.Clan != null && hero.Clan == Clan.PlayerClan) || !hero.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
            {
                SotorLog.Warn($"Undead lords: cannot raise {hero?.StringId} at {where} (state {hero?.HeroState}, clan {hero?.Clan?.StringId ?? "-"}, "
                              + $"race {race}, fields {(CanHold ? "ok" : "MISSING")}).");
                return false;
            }
            string name = hero.Name.ToString();
            Remains remains = Keep(hero);
            KillCharacterAction.ApplyByExecution(hero, Hero.MainHero, true, false);
            if (hero.IsAlive)
            {
                SotorLog.Info($"Undead lords: native refused to execute {name} ({hero.StringId}) at {where}; nothing raised.");
                return false;
            }

            void Step(string what, Action act)
            {
                try { act(); }
                catch (Exception ex) { SotorLog.Warn($"Undead lords: raising {hero.StringId}: {what} failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            Step("his remains", () => Restore(hero, remains));
            Step("his state", () => hero.ChangeState(Hero.CharacterStates.Active));
            Step("your clan", () => JoinYourClan(hero));
            Step("his race", () => GiveUndeadBody(hero, race));
            Step("your party", () => { if (hero.PartyBelongedTo != party) AddHeroToPartyAction.Apply(hero, party, false); });
            Step("his page", () => Remember(hero, raiser));
            if (!_set.Contains(hero.StringId))
            {
                _undead.Add(hero.StringId);
                _set.Add(hero.StringId);
            }
            SotorLog.Info($"Undead lords: {name} ({hero.StringId}) executed clanless and raised at {where}; {(hero.IsAlive ? "now an undead lord of your clan" : "STILL DEAD")}.");
            return hero.IsAlive;
        }

        private static void JoinYourClan(Hero lord)
        {
            if (lord.CompanionOf != null) lord.CompanionOf = null;
            if (lord.Occupation != Occupation.Lord) lord.SetNewOccupation(Occupation.Lord);
            if (lord.Clan != Clan.PlayerClan) lord.Clan = Clan.PlayerClan;
        }

        private static void Remember(Hero lord, Hero raiser = null)
        {
            try
            {
                raiser ??= SotorRaiseDeadBehavior.BestRaiserOf(MobileParty.MainParty) ?? Hero.MainHero;
                var line = SotorText.GetObject("sotor_undead_obituary");
                line.SetTextVariable("OBITUARY", lord.EncyclopediaText ?? TextObject.GetEmpty());
                StringHelpers.SetCharacterProperties("CHARACTER", lord.CharacterObject, line);
                StringHelpers.SetCharacterProperties("RAISER", raiser.CharacterObject, line);
                line.SetTextVariable("YEAR", CampaignTime.Now.GetYear.ToString());
                lord.EncyclopediaText = line;
                LogEntry.AddLogEntry(new SotorRaisedLogEntry(lord, raiser));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: the encyclopedia entry failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void EndPregnancy(Hero hero)
        {
            if (!hero.IsPregnant) return;
            try
            {
                var behavior = Campaign.Current.GetCampaignBehavior<PregnancyCampaignBehavior>();
                var field = AccessTools.Field(typeof(PregnancyCampaignBehavior), "_heroPregnancies");
                if (behavior != null && field?.GetValue(behavior) is System.Collections.IList list)
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        object p = list[i];
                        if (AccessTools.Field(p.GetType(), "Mother")?.GetValue(p) == hero) list.RemoveAt(i);
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Undead lords: ending the pregnancy failed ({ex.GetType().Name}): {ex.Message}");
            }
            hero.IsPregnant = false;
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.GameComponents.DefaultPregnancyModel),
        nameof(TaleWorlds.CampaignSystem.GameComponents.DefaultPregnancyModel.GetDailyChanceOfPregnancyForHero))]
    public static class SotorUndeadPregnancyPatch
    {
        public static void Postfix(Hero hero, ref float __result)
        {
            if (__result > 0f && (SotorUndeadLordsBehavior.IsBarren(hero) || SotorUndeadLordsBehavior.IsBarren(hero?.Spouse)))
                __result = 0f;
        }
    }

    [HarmonyPatch(typeof(Clan), nameof(Clan.GetHeirApparents))]
    public static class SotorUndeadHeirPatch
    {
        public static void Postfix(Dictionary<Hero, int> __result)
        {
            if (__result == null || __result.Count == 0) return;
            List<Hero> undead = null;
            foreach (Hero hero in __result.Keys)
            {
                if (SotorUndeadLordsBehavior.IsUndead(hero)) (undead ??= new List<Hero>()).Add(hero);
            }
            if (undead == null) return;
            foreach (Hero hero in undead) __result.Remove(hero);
        }
    }

    public class SotorRaisedLogEntry : LogEntry, IEncyclopediaLog, IChatNotification
    {
        [SaveableField(100)]
        public readonly Hero Risen;

        [SaveableField(101)]
        public readonly Hero Raiser;

        public SotorRaisedLogEntry(Hero risen, Hero raiser)
        {
            Risen = risen;
            Raiser = raiser;
        }

        public bool IsVisibleNotification => true;

        public override ChatNotificationType NotificationType => CivilianNotification(Raiser?.Clan);

        public override CampaignTime KeepInHistoryTime => CampaignTime.Never;

#if BL13

        public bool IsVisibleInEncyclopediaPageOf<T>(T obj) where T : MBObjectBase => obj == Risen || obj == Raiser;
#else
        public bool IsVisibleInEncyclopediaPageOf(MBObjectBase obj) => obj == Risen || obj == Raiser;
#endif

        public TextObject GetEncyclopediaText() => Text("sotor_undead_log");

        public TextObject GetNotificationText() => Text("sotor_undead_log_notice");

        public override string ToString() => GetEncyclopediaText().ToString();

        private TextObject Text(string id)
        {
            var text = SotorText.GetObject(id);
            if (Risen != null) StringHelpers.SetCharacterProperties("HERO", Risen.CharacterObject, text);
            if (Raiser != null) StringHelpers.SetCharacterProperties("RAISER", Raiser.CharacterObject, text);
            return text;
        }
    }
}
