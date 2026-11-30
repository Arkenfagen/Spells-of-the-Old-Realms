using System;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorLichTeaching
    {

        public const int ScrollsPerLesson = 5;
        public const int XpPerScroll = 1000;

        public const int XpPerDragonBlood = 10000;
        public static int XpPerItem(string itemId) => itemId == SotorPhylactery.DragonBloodId ? XpPerDragonBlood : XpPerScroll;
        private static int _lessonXp = XpPerScroll;

        public const string SpellcraftId = "spellcraft";
        public static readonly string[] Weapons = { "onehanded", "twohanded", "polearm", "bow", "crossbow", "throwing" };
        public static readonly string[] Field = { "riding", "athletics", "scouting", "tactics", "medicine", "engineering" };
        public static readonly string[] Rule = { "roguery", "charm", "leadership", "trade", "steward", "crafting" };
        public static readonly string[] Sea = { "mariner", "boatswain", "shipmaster" };

        public static bool CanAfford() => SotorPhylactery.CountInPacks(SotorPhylactery.ArcaneScrollId) >= 1;

        public static SkillObject Find(string key)
        {
            if (key == SpellcraftId) return SotorSkills.Spellcraft;
            try
            {
                foreach (var skill in Skills.All)
                    if (skill != null && string.Equals(skill.StringId, key, StringComparison.OrdinalIgnoreCase)) return skill;
            }
            catch { }
            return null;
        }

        public static bool AnyOf(string[] keys)
        {
            foreach (var k in keys) if (Find(k) != null) return true;
            return false;
        }

        public static void AskAmount(SkillObject skill) => AskAmount(skill, null, LichTaught, LichTaughtLevels);

        public static void AskAmount(SkillObject skill, string askId, string taughtId, string taughtLevelsId) => AskAmount(skill, askId, taughtId, taughtLevelsId, 0);

        public static void AskAmount(SkillObject skill, string askId, string taughtId, string taughtLevelsId, int cap)
        {
            SotorNextFrame.Run(() =>
            {
                try
                {
                    if (skill == null || Hero.MainHero == null) return;
                    int have = SotorPhylactery.CountInPacks(SotorPhylactery.ArcaneScrollId);
                    if (have <= 0) return;
                    _lessonXp = XpPerScroll;
                    _lessonCap = cap;
                    SotorLessonPopup.Open(skill, have, Math.Min(have, ScrollsPerLesson), n => Teach(skill, n, taughtId, taughtLevelsId, cap), askId);
                }
                catch (Exception ex) { SotorLog.Warn($"Lich teaching: the scroll slider failed ({ex.GetType().Name}): {ex.Message}"); }
            });
        }

        private static int _lessonCap;

        private static float Rate(Hero hero, SkillObject skill, int level)
        {
            try
            {
                var model = Campaign.Current.Models.CharacterDevelopmentModel;
                return Math.Max(1f, model.CalculateLearningRate(hero.CharacterAttributes, hero.HeroDeveloper.GetFocus(skill), level, skill).ResultNumber);
            }
            catch
            {
                return 1f;
            }
        }

        private static float XpMultiplier(Hero hero)
        {
            try
            {
                return Campaign.Current.Models.GenericXpModel.GetXpMultiplier(hero);
            }
            catch
            {
                return 1f;
            }
        }

        public static void Forecast(Hero hero, SkillObject skill, int scrolls, out int xp, out int fromLevel, out int toLevel)
        {
            xp = 0;
            fromLevel = toLevel = hero?.GetSkillValue(skill) ?? 0;
            if (hero?.HeroDeveloper == null || skill == null || scrolls <= 0) return;
            var model = Campaign.Current.Models.CharacterDevelopmentModel;
            float multiplier = XpMultiplier(hero);
            float total = hero.HeroDeveloper.GetSkillXp(skill);
            int level = fromLevel;
            float gained = 0f;
            for (int i = 0; i < scrolls; i++)
            {
                if (_lessonCap > 0 && level >= _lessonCap) break;
                float step = _lessonXp * Rate(hero, skill, level) * multiplier;
                gained += step;
                total += step;
                while (level < 1023 && total >= model.GetXpRequiredForSkillLevel(level + 1)) level++;
            }
            xp = (int)Math.Round(gained);
            toLevel = level;
        }

        public static void AskAmount(SkillObject skill, string askId, string taughtId, string taughtLevelsId, string itemId, string countId, string paidId)
        {
            SotorNextFrame.Run(() =>
            {
                try
                {
                    if (skill == null || Hero.MainHero == null) return;
                    int have = SotorPhylactery.CountInPacks(itemId);
                    if (have <= 0) return;
                    _lessonXp = XpPerItem(itemId);
                    _lessonCap = 0;
                    SotorLessonPopup.Open(skill, have, Math.Min(have, ScrollsPerLesson), n => Teach(skill, n, taughtId, taughtLevelsId, itemId, paidId), askId, countId);
                }
                catch (Exception ex) { SotorLog.Warn($"Lesson: the slider failed ({ex.GetType().Name}): {ex.Message}"); }
            });
        }

        public static void Teach(SkillObject skill, int count, string taughtId, string taughtLevelsId, string itemId, string paidId)
        {
            try
            {
                var hero = Hero.MainHero;
                if (skill == null || hero?.HeroDeveloper == null || count <= 0) return;
                int taken = SotorPhylactery.TakeFromPacks(itemId, count);
                if (taken <= 0)
                {
                    SotorLog.Warn($"Lesson: the {itemId} were gone when the lesson was given");
                    return;
                }
                if (paidId != null)
                {
                    var paid = SotorText.GetObject(paidId);
                    paid.SetTextVariable("COUNT", taken);
                    InformationManager.DisplayMessage(new InformationMessage(paid.ToString()));
                }
                int from = hero.GetSkillValue(skill);
                for (int i = 0; i < taken; i++)
                    hero.HeroDeveloper.AddSkillXp(skill, XpPerItem(itemId) * Rate(hero, skill, hero.GetSkillValue(skill)), false, false);
                int to = hero.GetSkillValue(skill);
                var msg = SotorText.GetObject(to > from ? taughtLevelsId : taughtId);
                msg.SetTextVariable("SKILL", skill.Name);
                msg.SetTextVariable("FROM", from);
                msg.SetTextVariable("TO", to);
                InformationManager.DisplayMessage(new InformationMessage(msg.ToString()));
                SotorLog.Info($"Lesson: {skill.StringId} {from} -> {to} ({taken} {itemId}).");
            }
            catch (Exception ex) { SotorLog.Warn($"Lesson failed: {ex.Message}"); }
        }

        private const string LichTaught = "sotor_myth_lich_taught", LichTaughtLevels = "sotor_myth_lich_taught_levels";

        public static void Teach(SkillObject skill, int scrolls) => Teach(skill, scrolls, LichTaught, LichTaughtLevels);

        public static void Teach(SkillObject skill, int scrolls, string taughtId, string taughtLevelsId, int cap = 0)
        {
            try
            {
                var hero = Hero.MainHero;
                if (skill == null || hero?.HeroDeveloper == null || scrolls <= 0) return;
                int from = hero.GetSkillValue(skill);
                float before = hero.HeroDeveloper.GetSkillXp(skill);
                int taken = 0;
                if (cap > 0)
                {

                    for (int i = 0; i < scrolls; i++)
                    {
                        if (hero.GetSkillValue(skill) >= cap) break;
                        if (SotorPhylactery.TakeFromPacks(SotorPhylactery.ArcaneScrollId, 1) <= 0) break;
                        taken++;
                        hero.HeroDeveloper.AddSkillXp(skill, XpPerScroll * Rate(hero, skill, hero.GetSkillValue(skill)), false, false);
                    }
                    if (taken <= 0)
                    {
                        SotorLog.Info($"Lich teaching: {skill.StringId} already at the teacher's ceiling ({cap}); no scroll taken.");
                        return;
                    }
                }
                else
                {
                    taken = SotorPhylactery.TakeFromPacks(SotorPhylactery.ArcaneScrollId, scrolls);
                    if (taken <= 0)
                    {
                        SotorLog.Warn("Lich teaching: the scrolls were gone when the lesson was given");
                        return;
                    }
                    for (int i = 0; i < taken; i++)
                    {

                        hero.HeroDeveloper.AddSkillXp(skill, XpPerScroll * Rate(hero, skill, hero.GetSkillValue(skill)), false, false);
                    }
                }
                int to = hero.GetSkillValue(skill);

                var msg = SotorText.GetObject(to > from ? (taughtLevelsId ?? LichTaughtLevels) : (taughtId ?? LichTaught));
                msg.SetTextVariable("SKILL", skill.Name);
                msg.SetTextVariable("FROM", from);
                msg.SetTextVariable("TO", to);
                InformationManager.DisplayMessage(new InformationMessage(msg.ToString()));
                SotorMythicPathBehavior.Current?.RefreshQuest();
                SotorLog.Info($"Lich teaching: {skill.StringId} {from} -> {to} ({taken} scroll(s), {Math.Round(hero.HeroDeveloper.GetSkillXp(skill) - before)} XP)");
            }
            catch (Exception ex) { SotorLog.Warn($"Lich teaching failed: {ex.Message}"); }
        }
    }
}
