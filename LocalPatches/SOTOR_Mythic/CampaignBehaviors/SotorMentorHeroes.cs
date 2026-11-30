using System;
using System.Linq;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMentorHeroes
    {

        public const int LichAge = 1727;
        public const int VisitorAge = 1717;

        public sealed class Prowess
        {
            public int OtherSkills, Spellcraft, Attribute, Level;
        }

        public static readonly Prowess LichProwess = new Prowess { OtherSkills = 230, Spellcraft = 666, Attribute = 10, Level = 62 };
        public static readonly Prowess VisitorProwess = new Prowess { OtherSkills = 240, Spellcraft = 666, Attribute = 8, Level = 50 };

        public static Hero Lich(bool create = true) => Get(SotorMentorDialogs.LichId, LichAge, LichTraits, LichProwess, create, _ => LichSpellcraftPerks());

        public static Hero Visitor(bool create = true) => Get(SotorMentorDialogs.VisitingLichId, VisitorAge, VisitorTraits, VisitorProwess, create, VisitorSpellcraftPerks);

        public const int ElderAge = 817;
        public const int ElderApparentAge = 45;
        public static readonly Prowess ElderProwess = new Prowess { OtherSkills = 150, Spellcraft = 0, Attribute = 10, Level = 41 };
        private static readonly int[] ElderTraits = { -1, 2, 1, 0, 1 };

        public static Hero Elder(bool create = true) => Get(SotorMentorDialogs.VampireId, ElderAge, ElderTraits, ElderProwess, create, ElderPerks);

        public const string VeiledLichId = "sotor_veiled_lich";
        public const int VashAge = 1628;
        public static readonly Prowess VashProwess = new Prowess { OtherSkills = 260, Spellcraft = 666, Attribute = 10, Level = 60 };
        private static readonly int[] VashTraits = { -2, 0, -2, -2, 2 };

        public static Hero Vash(bool create = true) => Get(VeiledLichId, VashAge, VashTraits, VashProwess, create, _ => LichSpellcraftPerks());

        public const string VashChampionId = "sotor_vashti_champion";
        public const int ChampionAge = 32;
        public static readonly Prowess ChampionProwess = new Prowess { OtherSkills = 100, Spellcraft = 0, Attribute = 10, Level = 26 };
        private static readonly int[] ChampionTraits = { 0, 0, 0, 0, 0 };

        public static Hero Champion(bool create = true) => Get(VashChampionId, ChampionAge, ChampionTraits, ChampionProwess, create, ElderPerks, false);

        public const string CountId = "sotor_gravemoot_count", WraithId = "sotor_gravemoot_wraith";
        public const int CountAge = 321, CountApparentAge = 22;

        public const int WraithAge = 1084, WraithApparentAge = 30;
        public static readonly Prowess CastProwess = new Prowess { OtherSkills = 100, Spellcraft = 0, Attribute = 5, Level = 36 };
        private static readonly int[] NoTraits = { 0, 0, 0, 0, 0 };

        public static Hero Count(bool create = true) => Get(CountId, CountAge, NoTraits, CastProwess, create, _ => new PerkObject[0]);

        public static Hero Wraith(bool create = true) => Get(WraithId, WraithAge, NoTraits, CastProwess, create, _ => new PerkObject[0]);

        public const string TournamentMasterId = "sotor_tournament_master";
        public const int MasterAge = 187, MasterApparentAge = 32;
        public static readonly Prowess MasterProwess = new Prowess { OtherSkills = 100, Spellcraft = 0, Attribute = 5, Level = 30 };

        public static Hero TournamentMaster(bool create = true) => Get(TournamentMasterId, MasterAge, NoTraits, MasterProwess, create, _ => new PerkObject[0]);

        public const string CountessId = "sotor_vampire_countess";
        public const int CountessAge = 446, CountessApparentAge = 28;
        public const int CountessSpellcraft = 300;
        public static readonly Prowess CountessProwess = new Prowess { OtherSkills = 150, Spellcraft = CountessSpellcraft, Attribute = 8, Level = 30 };

        public const int CountessYoursSpellcraft = 300;

        public static void WhenYours(Hero hero)
        {
            if (hero == null || hero.StringId != CountessId) return;
            try
            {
                SkillObject magic = SOTOR.AbilitySystem.SotorSkills.Spellcraft;
                if (magic != null && hero.GetSkillValue(magic) < CountessYoursSpellcraft) hero.SetSkillValue(magic, CountessYoursSpellcraft);
                var info = hero.GetExtendedInfo();
                bool had = info != null && info.AcquiredLores.Contains(SOTOR.AbilitySystem.SotorLores.DarkMagic);
                info?.AddLore(SOTOR.AbilitySystem.SotorLores.LoreOfNecromancy);
                info?.AddLore(SOTOR.AbilitySystem.SotorLores.DarkMagic);
                if (!had) SotorLog.Info($"Mentor heroes: the Countess rides with you: Spellcraft {hero.GetSkillValue(magic)}, Necromancy and Dark Magic.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: the Countess's magic was not set ({ex.GetType().Name}): {ex.Message}");
            }
        }
        private static readonly int[] CountessTraits = { -1, 0, -2, 0, 2 };

        public static Hero Countess(bool create = true) => Get(CountessId, CountessAge, CountessTraits, CountessProwess, create, _ => LichSpellcraftPerks());

        public const string HalderId = "sotor_wh_halder";
        public const int HalderAge = 58;
        private const int HalderSeed = 1517;
        public static readonly Prowess HalderProwess = new Prowess { OtherSkills = 150, Spellcraft = 0, Attribute = 10, Level = 36 };

        public static Hero Halder(bool create = true)
        {
            Hero hero = Get(HalderId, HalderAge, new[] { 0, 0, 0, 0, 0 }, HalderProwess, create, ElderPerks);
            HalderKindred(hero);
            return hero;
        }

        public const string ServantId = "sotor_servant_necromancer";
        public const int ServantAge = 52;
        public static readonly Prowess ServantProwess = new Prowess { OtherSkills = 55, Spellcraft = 200, Attribute = 6, Level = 26 };
        private static readonly int[] ServantTraits = { -1, -1, 0, -1, 1 };

        public static Hero Servant(bool create = true)
        {
            Hero hero = Get(ServantId, ServantAge, ServantTraits, ServantProwess, create, _ => ServantSpellcraftPerks(), SotorServant.Met);
            if (hero != null) SotorServant.AfterGet(hero);
            return hero;
        }

        public const string CalibanId = "sotor_caliban";
        public const int CalibanAge = 1126, CalibanApparentAge = 40;
        public static readonly Prowess CalibanProwess = new Prowess { OtherSkills = 245, Spellcraft = 666, Attribute = 10, Level = 60 };
        private static readonly int[] CalibanTraits = { -2, -1, 0, -1, 1 };
        private static readonly string[] CalibanLores = { SOTOR.AbilitySystem.SotorLores.DarkMagic, SOTOR.AbilitySystem.SotorLores.HighMagic, SOTOR.AbilitySystem.SotorLores.LoreOfNecromancy };

        public static Hero Caliban(bool create = true)
        {
            Hero hero = Get(CalibanId, CalibanAge, CalibanTraits, CalibanProwess, create, _ => LichSpellcraftPerks(), SotorCaliban.Met);
            if (hero != null)
            {
                SotorCaliban.AfterGet(hero);
                GiveMagic(hero, CalibanLores);
            }
            return hero;
        }

        private static void GiveMagic(Hero hero, string[] lores)
        {
            try
            {
                var info = hero.GetExtendedInfo();
                if (info == null) return;
                hero.AddAttribute("AbilityUser");
                hero.AddAttribute("SpellCaster");
                int added = 0;
                foreach (string lore in lores)
                {
                    if (!info.HasLore(lore)) { info.AddLore(lore); added++; }
                    foreach (var t in SOTOR.AbilitySystem.AbilityFactory.GetTemplatesByLore(lore))
                    {
                        if (t?.StringID == null) continue;
                        if (!info.HasSpell(t.StringID)) { info.AddSpell(t.StringID); added++; }
                        if (!hero.HasAbility(t.StringID)) hero.AddAbility(t.StringID);
                    }
                }
                if (added > 0) SotorLog.Info($"Mentor heroes: {hero.StringId} knows {string.Join(", ", lores)} and every spell of them ({added} new).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero.StringId}'s magic could not be given ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string FlameId = "sotor_servant_flame";
        public const int FlameAge = 49;
        private const int FlameSeed = 3114;

        public static readonly Prowess FlameProwess = new Prowess { OtherSkills = 60, Spellcraft = 300, Attribute = 6, Level = 28 };
        private static readonly int[] FlameTraits = { -2, 0, -2, -1, 2 };

        private const int FlameAthletics = 300;

        public static Hero Flame(bool create = true)
        {
            Hero hero = Get(FlameId, FlameAge, FlameTraits, FlameProwess, create,
                _ => LichSpellcraftPerks().Concat(SkillPerks(DefaultSkills.Athletics, FlameAthletics)).ToArray(), SotorServantFlame.Met);
            if (hero != null) SotorServantFlame.AfterGet(hero);
            return hero;
        }

        internal static BodyProperties FlameBody(CharacterObject who)
        {
            MBBodyProperty range = who.BodyPropertyRange;
            return FaceGen.GetRandomBodyProperties(who.Race, who.IsFemale, who.GetBodyPropertiesMin(true), who.GetBodyPropertiesMax(true),
                0, FlameSeed, range?.HairTags, range?.BeardTags, range?.TattooTags, 0f);
        }

        private static void WearFlameFace(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                StaticBodyProperties face = FlameBody(hero.CharacterObject).StaticProperties;
                if (face.Equals(hero.StaticBodyProperties)) return;
                hero.StaticBodyProperties = face;
                SotorLog.Info($"Mentor heroes: {hero.StringId} has her own face.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept her old face ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static PerkObject[] SkillPerks(SkillObject skill, int upTo)
        {
            try
            {
                return PerkObject.All.Where(p => p != null && p.Skill == skill && p.RequiredSkillValue <= upTo).ToArray();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: no {skill?.StringId} perks listed ({ex.GetType().Name}): {ex.Message}");
                return new PerkObject[0];
            }
        }

        private static PerkObject[] ServantSpellcraftPerks() => new[]
        {
            SOTOR.AbilitySystem.SotorPerks.EntrySpells, SOTOR.AbilitySystem.SotorPerks.Selfish,
            SOTOR.AbilitySystem.SotorPerks.AdeptSpells, SOTOR.AbilitySystem.SotorPerks.OverCaster,
            SOTOR.AbilitySystem.SotorPerks.MasterSpells,
        };

        private static void HalderKindred(Hero hero)
        {
            if (hero?.CharacterObject == null || !hero.IsAlive || !SotorBloodPath.Flag(SotorBloodPath.KHalderTurned)) return;
            try
            {
                int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (race <= 0 || hero.CharacterObject.Race == race) return;
                hero.CharacterObject.Race = race;
                SotorLog.Info($"Mentor heroes: {HalderId} is the Countess's kindred now (race {SotorUndeadLordsBehavior.VampireRaceId} = {race}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {HalderId} could not be made kindred ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void HalderExecuted()
        {
            try
            {
                Hero hero = Campaign.Current?.CampaignObjectManager?.Find<Hero>(HalderId);
                if (hero == null || !hero.IsAlive) return;
                KillCharacterAction.ApplyByExecution(hero, Hero.MainHero, false);
                SotorLog.Info($"Mentor heroes: {HalderId} executed; his page reads {(hero.IsAlive ? "ALIVE (a mod kept him)" : "dead")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {HalderId} could not be marked dead ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static BodyProperties HalderBody(CharacterObject who)
        {
            MBBodyProperty range = who.BodyPropertyRange;
            BodyProperties body = FaceGen.GetRandomBodyProperties(who.Race, who.IsFemale, who.GetBodyPropertiesMin(true), who.GetBodyPropertiesMax(true),
                0, HalderSeed, range?.HairTags, range?.BeardTags, range?.TattooTags, 0f);
            TaleWorlds.MountAndBlade.FaceGenerationParams face = TaleWorlds.MountAndBlade.FaceGenerationParams.Create();
            TaleWorlds.MountAndBlade.MBBodyProperties.GetParamsFromKey(ref face, body, false, false);
            if (face.CurrentHair != 0)
            {
                face.CurrentHair = 0;
                TaleWorlds.MountAndBlade.MBBodyProperties.ProduceNumericKeyWithParams(face, false, false, ref body);
            }
            return body;
        }

        private static void WearHalderFace(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                StaticBodyProperties face = HalderBody(hero.CharacterObject).StaticProperties;
                if (face.Equals(hero.StaticBodyProperties)) return;
                hero.StaticBodyProperties = face;
                SotorLog.Debug($"Mentor heroes: {hero.StringId} has his own bald face.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old face ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static readonly System.Collections.Generic.Dictionary<string, string> Cultures = new System.Collections.Generic.Dictionary<string, string>
        {
            [SotorMentorDialogs.VampireId] = "sotor_vampires",
            [CountId] = "sotor_vampires",
            [CountessId] = "sotor_vampires",
        };

        private static PerkObject[] ElderPerks(Hero hero)
        {
            var spellcraft = SOTOR.AbilitySystem.SotorSkills.Spellcraft;
            return PerkObject.All
                .Where(p => p?.Skill != null && p.Skill != spellcraft && p.RequiredSkillValue <= hero.GetSkillValue(p.Skill))
                .ToArray();
        }

        private static readonly int[] LichTraits = { -2, 0, -1, 0, 2 };
        private static readonly int[] VisitorTraits = { -1, 0, 0, -1, 1 };

        public static void OnSessionLaunched()
        {
            Lich(false);
            Visitor(false);
            Elder(false);
            Vash(false);
            Champion(false);
            Count(false);
            Wraith(false);
            TournamentMaster(false);
            Countess(false);
            Halder(false);
            Servant(false);
            Caliban(false);
            Flame(false);
        }

        public static void Slain(Hero killer)
        {
            SotorLog.Info("Mentor heroes: the Ancient Lich's body is broken at the first meeting; his phylactery stands, so his entry stays alive.");
        }

        internal static string StoryDeathOf;

        public static void CanHeroDie(Hero hero, KillCharacterAction.KillCharacterActionDetail cause, ref bool result)
        {
            if (hero == null) return;
            if (StoryDeathOf != null && hero.StringId == StoryDeathOf) return;
            if (hero.StringId == SotorMentorDialogs.LichId || hero.StringId == SotorMentorDialogs.VisitingLichId
                || hero.StringId == SotorMentorDialogs.VampireId || hero.StringId == VeiledLichId || hero.StringId == VashChampionId
                || hero.StringId == CountId || hero.StringId == WraithId || hero.StringId == TournamentMasterId
                || hero.StringId == CountessId || hero.StringId == CalibanId) result = false;

            else if (hero.StringId == ServantId && !SotorServantInterlude.ServantMortal) result = false;
            else if (hero.StringId == FlameId && SotorServantFlame.Protected) result = false;
        }

        private static Hero Get(string id, int age, int[] traits, Prowess prowess, bool create, Func<Hero, PerkObject[]> perks, bool listed = true)
        {
            try
            {
                if (Campaign.Current == null) return null;
                Hero hero = Campaign.Current.CampaignObjectManager.Find<Hero>(id);
                if (hero == null)
                {
                    if (!create) return null;
                    var character = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                    if (character == null) return null;
                    HeroCreator.CreateBasicHero(id, character, out hero, true);
                    if (hero == null) return null;
                    hero.SetName(character.Name, character.Name);
                    hero.SetBirthDay(CampaignTime.YearsFromNow(-age));
                    hero.ChangeState(Hero.CharacterStates.Disabled);
                    if (listed) hero.SetHasMet();
                    SotorLog.Info($"Mentor heroes: {id} is now {(listed ? "an encyclopedia NPC" : "a hero (not in the encyclopedia)")}, aged {(int)hero.Age}.");
                }
                if (hero.CharacterObject != null) hero.CharacterObject.HiddenInEncyclopedia = !listed;
                if (!listed) hero.HiddenInEncyclopedia = true;

                if (id != ServantId && id != CalibanId && id != FlameId) WearXmlName(hero);
                WearCulture(hero);
                if (id == WraithId) KeepWraithBirthday(hero);

                else if (KeepsHisAge(id)) { }
                else KeepAge(hero, age);
                SetTraits(hero, traits);

                bool companion = hero.CompanionOf != null || (hero.Clan != null && hero.Clan == Clan.PlayerClan);
                if (!companion) WearXmlOutfit(hero);
                if (id == CountId) WearCountFace(hero);
                else if (id == TournamentMasterId) WearMasterFace(hero);
                else if (id == VashChampionId) WearChampionBody(hero);
                else if (id == CountessId) WearCountessFace(hero);
                else if (id == HalderId) WearHalderFace(hero);
                else if (id == FlameId) WearFlameFace(hero);
                else WearXmlFace(hero);
                if (!companion)
                {
                    LearnXmlSkills(hero, prowess);
                    LearnPerks(hero, perks(hero));

                    if (id == VashChampionId) DropPerksAbove(hero, DefaultSkills.Throwing);
                    Heal(hero);
                }

                if (id != ServantId) LeaveBanditClan(hero);
                HideOldCopies(id);
                return hero;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {id} could not be made ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private static void WearXmlName(Hero hero)
        {
            try
            {
                var character = MBObjectManager.Instance.GetObject<CharacterObject>(hero.StringId);
                if (character?.Name == null || hero.Name?.ToString() == character.Name.ToString()) return;
                SotorLog.Info($"Mentor heroes: {hero.StringId} renamed from {hero.Name} to {character.Name} (the XML's name).");
                hero.SetName(character.Name, character.Name);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero.StringId}'s name could not be refreshed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void SetTraits(Hero hero, int[] levels)
        {
            TraitObject[] traits = { DefaultTraits.Mercy, DefaultTraits.Valor, DefaultTraits.Honor, DefaultTraits.Generosity, DefaultTraits.Calculating };
            for (int i = 0; i < traits.Length && i < levels.Length; i++)
            {
                if (traits[i] != null && hero.GetTraitLevel(traits[i]) != levels[i]) hero.SetTraitLevel(traits[i], levels[i]);
            }
        }

        private static void WearXmlOutfit(Hero hero)
        {
            try
            {
                var roster = MBObjectManager.Instance.GetObject<MBEquipmentRoster>(hero.StringId);
                if (roster?.AllEquipments == null) return;
                Equipment battle = null, civilian = null;
                foreach (var e in roster.AllEquipments)
                {
                    if (e == null) continue;
                    if (e.IsCivilian) { if (civilian == null) civilian = e; }
                    else if (battle == null) battle = e;
                }
                bool changed = false;
                if (battle != null && !SameItems(hero.BattleEquipment, battle)) { hero.BattleEquipment.FillFrom(battle, false); changed = true; }
                if (civilian != null && !SameItems(hero.CivilianEquipment, civilian)) { hero.CivilianEquipment.FillFrom(civilian, false); changed = true; }
                if (changed) SotorLog.Info($"Mentor heroes: {hero.StringId} wears the outfit of sotor_mythic_mentors.xml again.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old outfit ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WearXmlFace(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                StaticBodyProperties xml = hero.CharacterObject.GetBodyPropertiesMin(true).StaticProperties;
                if (xml.Equals(hero.StaticBodyProperties)) return;
                hero.StaticBodyProperties = xml;
                SotorLog.Info($"Mentor heroes: {hero.StringId} has the face of sotor_mythic_mentors.xml again.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old face ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WearChampionBody(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                BodyProperties body = SOTOR.AbilitySystem.Missions.SotorGravemootMarket.ChampionBody(hero.CharacterObject);
                if (!body.StaticProperties.Equals(hero.StaticBodyProperties))
                {
                    hero.StaticBodyProperties = body.StaticProperties;
                    SotorLog.Info($"Mentor heroes: {hero.StringId} has the champion's own tall body.");
                }
                hero.Weight = SOTOR.AbilitySystem.Missions.SotorGravemootMarket.ChampionWeight;
                hero.Build = SOTOR.AbilitySystem.Missions.SotorGravemootMarket.ChampionBuild;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old body ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WearCountFace(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                StaticBodyProperties face = SOTOR.AbilitySystem.Missions.SotorGravemootPreview.CountFace(hero.CharacterObject).StaticProperties;
                if (face.Equals(hero.StaticBodyProperties)) return;
                hero.StaticBodyProperties = face;
                SotorLog.Info($"Mentor heroes: {hero.StringId} has the Count's own face.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old face ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WearCountessFace(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                StaticBodyProperties face = SOTOR.AbilitySystem.Missions.SotorVampireHouse.CountessBody(hero.CharacterObject).StaticProperties;
                if (face.Equals(hero.StaticBodyProperties)) return;
                hero.StaticBodyProperties = face;
                SotorLog.Debug($"Mentor heroes: {hero.StringId} has the Countess's dark hair.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept her old face ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WearMasterFace(Hero hero)
        {
            try
            {
                if (hero.CharacterObject == null) return;
                StaticBodyProperties face = SOTOR.AbilitySystem.Missions.SotorGravemootPreview.MasterFace(hero.CharacterObject).StaticProperties;
                if (face.Equals(hero.StaticBodyProperties)) return;
                hero.StaticBodyProperties = face;
                SotorLog.Info($"Mentor heroes: {hero.StringId} has the Arena Master's own face.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old face ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WearCulture(Hero hero)
        {
            try
            {
                if (!Cultures.TryGetValue(hero.StringId, out string cultureId)) return;
                CultureObject culture = MBObjectManager.Instance.GetObject<CultureObject>(cultureId);
                if (culture == null || hero.Culture == culture) return;
                string before = hero.Culture?.StringId;
                hero.Culture = culture;
                SotorLog.Info($"Mentor heroes: {hero.StringId} is of the {cultureId} culture now (was {before ?? "none"}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old culture ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void LearnXmlSkills(Hero hero, Prowess prowess)
        {
            try
            {
                var xml = hero.CharacterObject?.GetDefaultCharacterSkills();
                SkillObject magic = SOTOR.AbilitySystem.SotorSkills.Spellcraft;
                int raised = 0;
                foreach (SkillObject skill in Skills.All)
                {
                    if (skill == null || skill == magic) continue;
                    int listed = xml != null ? xml.Skills.GetPropertyValue(skill) : 0;
                    int want = listed > 0 ? listed : prowess.OtherSkills;
                    if (want != hero.GetSkillValue(skill)) { hero.SetSkillValue(skill, want); raised++; }
                }
                if (magic != null && prowess.Spellcraft != hero.GetSkillValue(magic)) { hero.SetSkillValue(magic, prowess.Spellcraft); raised++; }
                int attributes = 0;
                if (hero.HeroDeveloper != null)
                {
                    foreach (CharacterAttribute attribute in Attributes.All)
                    {
                        if (attribute == null) continue;
                        int have = hero.GetAttributeValue(attribute);
                        if (have >= prowess.Attribute) continue;
                        hero.HeroDeveloper.AddAttribute(attribute, prowess.Attribute - have, false);
                        attributes++;
                    }
                }
                bool levelled = hero.Level < prowess.Level;
                if (levelled) hero.Level = prowess.Level;
                if (raised > 0 || attributes > 0 || levelled)
                    SotorLog.Info($"Mentor heroes: {hero.StringId} set: {raised} skill(s), {attributes} attribute(s){(levelled ? $", level {hero.Level}" : "")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept his old skills ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static PerkObject[] LichSpellcraftPerks() => new[]
        {
            SOTOR.AbilitySystem.SotorPerks.EntrySpells, SOTOR.AbilitySystem.SotorPerks.Selfish,
            SOTOR.AbilitySystem.SotorPerks.AdeptSpells, SOTOR.AbilitySystem.SotorPerks.Librarian,
            SOTOR.AbilitySystem.SotorPerks.OverCaster, SOTOR.AbilitySystem.SotorPerks.MasterSpells,
            SOTOR.AbilitySystem.SotorPerks.Catalyst, SOTOR.AbilitySystem.SotorPerks.Improvision,
            SOTOR.AbilitySystem.SotorPerks.ArcaneLink, SOTOR.AbilitySystem.SotorPerks.Archmage,
        };

        private static PerkObject[] VisitorSpellcraftPerks(Hero hero)
        {
            DropPerk(hero, SOTOR.AbilitySystem.SotorPerks.Selfish);
            return new[]
            {
                SOTOR.AbilitySystem.SotorPerks.EntrySpells, SOTOR.AbilitySystem.SotorPerks.WellControlled,
                SOTOR.AbilitySystem.SotorPerks.AdeptSpells, SOTOR.AbilitySystem.SotorPerks.Librarian,
                SOTOR.AbilitySystem.SotorPerks.OverCaster, SOTOR.AbilitySystem.SotorPerks.MasterSpells,
                SOTOR.AbilitySystem.SotorPerks.Catalyst, SOTOR.AbilitySystem.SotorPerks.Improvision,
                SOTOR.AbilitySystem.SotorPerks.ArcaneLink, SOTOR.AbilitySystem.SotorPerks.Archmage,
            };
        }

        internal static int DropPerksAbove(Hero hero, SkillObject skill)
        {
            if (hero == null || skill == null) return 0;
            int dropped = 0;
            int have = hero.GetSkillValue(skill);
            foreach (PerkObject perk in PerkObject.All.Where(p => p?.Skill == skill && p.RequiredSkillValue > have).ToList())
            {
                if (!hero.GetPerkValue(perk)) continue;
                DropPerk(hero, perk);
                if (!hero.GetPerkValue(perk)) dropped++;
            }
            return dropped;
        }

        private static void DropPerk(Hero hero, PerkObject perk)
        {
            try
            {
                if (hero == null || perk == null || !hero.GetPerkValue(perk)) return;
                var set = HarmonyLib.AccessTools.Method(typeof(Hero), "SetPerkValueInternal");
                if (set == null) return;
                set.Invoke(hero, new object[] { perk, false });
                SotorLog.Info($"Mentor heroes: {hero.StringId} gave up {perk.StringId}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} kept {perk?.StringId} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const int ServantLichSpellcraft = 300;

        internal static void LesserLichPowers(Hero hero)
        {
            try
            {
                SkillObject magic = SOTOR.AbilitySystem.SotorSkills.Spellcraft;
                if (hero == null || magic == null) return;
                if (hero.GetSkillValue(magic) < ServantLichSpellcraft) hero.SetSkillValue(magic, ServantLichSpellcraft);
                LearnPerks(hero, LichSpellcraftPerks());
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: the Servant Lich's powers were not set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void LearnPerks(Hero hero, PerkObject[] perks)
        {
            try
            {
                if (hero.HeroDeveloper == null) return;
                int added = 0;
                foreach (PerkObject perk in perks)
                {
                    if (perk == null || hero.GetPerkValue(perk)) continue;
                    hero.HeroDeveloper.AddPerk(perk);
                    added++;
                }
                if (added > 0) SotorLog.Info($"Mentor heroes: {hero.StringId} learned {added} perk(s).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId}'s perks were not set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Heal(Hero hero)
        {
            try
            {
                if (hero.HitPoints < hero.MaxHitPoints) hero.HitPoints = hero.MaxHitPoints;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} was not healed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void LeaveBanditClan(Hero hero)
        {
            try
            {
                Clan clan = hero.Clan;
                if (clan == null || !clan.IsBanditFaction) return;
                hero.Clan = null;
                SotorLog.Info($"Mentor heroes: {hero.StringId} left the clan {clan.StringId} (a bandit clan's heroes are not in the encyclopedia).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId} could not leave his clan ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void KeepAge(Hero hero, int age)
        {
            try
            {
                var start = Campaign.Current?.Models?.CampaignTimeModel?.CampaignStartTime;
                float expected = age + (start.HasValue ? start.Value.ElapsedYearsUntilNow : 0f);
                if (Math.Abs(hero.Age - expected) <= 1f) return;
                hero.SetBirthDay(CampaignTime.YearsFromNow(-expected));
                SotorLog.Info($"Mentor heroes: {hero.StringId} is now aged {(int)hero.Age}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId}'s age was not set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static bool KeepsHisAge(string id) => id == HalderId || id == ServantId || id == FlameId;

        private static void KeepWraithBirthday(Hero hero)
        {
            try
            {
                var start = Campaign.Current?.Models?.CampaignTimeModel?.CampaignStartTime;
                if (!start.HasValue)
                {
                    KeepAge(hero, WraithAge);
                    return;
                }
                CampaignTime born = CampaignTime.Years(start.Value.GetYear - WraithAge);
                if (Math.Abs(hero.BirthDay.ToDays - born.ToDays) < 1.0) return;
                hero.SetBirthDay(born);
                SotorLog.Info($"Mentor heroes: {hero.StringId} was born on the first day of year {born.GetYear}; aged {(int)hero.Age}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentor heroes: {hero?.StringId}'s birthday was not set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool SameItems(Equipment a, Equipment b)
        {
            if (a == null || b == null) return false;
            for (int i = 0; i < (int)EquipmentIndex.NumEquipmentSetSlots; i++)
            {
                var x = a[(EquipmentIndex)i].Item;
                var y = b[(EquipmentIndex)i].Item;
                if (x != y) return false;
            }
            return true;
        }

        private static void HideOldCopies(string id)
        {
            foreach (Hero h in Hero.DeadOrDisabledHeroes)
            {
                if (h == null || h.StringId == id || h.HiddenInEncyclopedia) continue;
                if (h.CharacterObject?.OriginalCharacter?.StringId != id) continue;
                h.HiddenInEncyclopedia = true;
                SotorLog.Info($"Mentor heroes: the old copy {h.StringId} of {id} is hidden from the encyclopedia.");
            }
        }
    }
}
