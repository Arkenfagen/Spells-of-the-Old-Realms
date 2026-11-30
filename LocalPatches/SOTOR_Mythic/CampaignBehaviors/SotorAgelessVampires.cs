using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorAgelessVampires
    {
        private const string Prefix = "apparent_age:";
        private static Dictionary<string, int> _ages = new Dictionary<string, int>();
        private static bool _hooked;

        public static int ApparentAge(Hero hero)
            => hero?.StringId != null && _ages.TryGetValue(hero.StringId, out int age) ? age : 0;

        public static void Ensure()
        {
            Refresh();
            Hook();
        }

        public static void Refresh()
        {
            try
            {

                var ages = new Dictionary<string, int>
                {
                    [SotorMentorDialogs.VampireId] = SotorMentorHeroes.ElderApparentAge,
                    [SotorMentorHeroes.CountId] = SotorMentorHeroes.CountApparentAge,
                    [SotorMentorHeroes.WraithId] = SotorMentorHeroes.WraithApparentAge,
                    [SotorMentorHeroes.TournamentMasterId] = SotorMentorHeroes.MasterApparentAge,

                    [SotorMentorHeroes.CountessId] = SotorMentorHeroes.CountessApparentAge,

                    [SotorMentorHeroes.CalibanId] = SotorMentorHeroes.CalibanApparentAge,
                };

                Hero rowan = SotorHunterHideout.RowanAnyState;
                if (rowan != null) ages[rowan.StringId] = SOTOR.AbilitySystem.Missions.SotorVampireHouse.RowanAge;
                var b = SotorMythicPathBehavior.Current;
                if (b != null)
                {
                    if (SotorMythicPathBehavior.IsVampire(Hero.MainHero)) Note(b, Hero.MainHero, ages);
                    foreach (string id in b.Thralls)
                    {
                        Hero thrall = Campaign.Current?.CampaignObjectManager?.Find<Hero>(id);
                        if (thrall != null) Note(b, thrall, ages);
                    }

                    foreach (Hero h in Hero.AllAliveHeroes)
                    {
                        if (h == null || ages.ContainsKey(h.StringId)) continue;
                        var kind = SotorMythicGifts.KindOf(h);

                        if (kind == SotorMythicGifts.UndeadKind.None || kind == SotorMythicGifts.UndeadKind.Skeleton
                            || kind == SotorMythicGifts.UndeadKind.LesserLich) continue;
                        Note(b, h, ages);
                    }
                }
                _ages = ages;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Ageless vampires: refresh failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Note(SotorMythicPathBehavior b, Hero hero, Dictionary<string, int> ages)
        {
            string key = Prefix + hero.StringId;
            int age = b.Get(key);
            if (age <= 0)
            {
                age = Math.Max(1, (int)hero.Age);
                b.SetValue(key, age);
                SotorLog.Info($"Ageless vampires: {hero.StringId} keeps the face of a {age}-year-old.");
            }
            ages[hero.StringId] = age;
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                Patch(harmony, AccessTools.Method(typeof(CharacterObject), nameof(CharacterObject.GetBodyProperties)), nameof(BodyPostfix));
                Patch(harmony, AccessTools.Method(typeof(CharacterObject), nameof(CharacterObject.GetBodyPropertiesMin)), nameof(BodyBoundPostfix));
                Patch(harmony, AccessTools.Method(typeof(CharacterObject), nameof(CharacterObject.GetBodyPropertiesMax)), nameof(BodyBoundPostfix));
                Patch(harmony, AccessTools.PropertyGetter(typeof(CharacterObject), nameof(CharacterObject.Age)), nameof(AgePostfix));
                Patch(harmony, AccessTools.PropertyGetter(typeof(Hero), nameof(Hero.BodyProperties)), nameof(HeroBodyPostfix));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Ageless vampires: hook failed ({ex.GetType().Name}): {ex.Message}. Vampires' faces age.");
            }
        }

        private static void Patch(Harmony harmony, MethodInfo target, string postfix)
        {
            if (target == null)
            {
                SotorLog.Warn($"Ageless vampires: no target for {postfix} - not applied there.");
                return;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorAgelessVampires)
                .GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic)));
            SotorLog.Info($"Ageless vampires: hooked {target.DeclaringType?.Name}.{target.Name}.");
        }

        private static BodyProperties WithAge(BodyProperties body, int age)
            => new BodyProperties(new DynamicBodyProperties(age, body.Weight, body.Build), body.StaticProperties);

        private static void BodyPostfix(CharacterObject __instance, ref BodyProperties __result)
        {
            if (__instance == null || !__instance.IsHero) return;
            int age = ApparentAge(__instance.HeroObject);
            if (age > 0) __result = WithAge(__result, age);
        }

        private static void BodyBoundPostfix(CharacterObject __instance, bool returnBaseValue, ref BodyProperties __result)
        {
            if (returnBaseValue) return;
            BodyPostfix(__instance, ref __result);
        }

        private static void AgePostfix(CharacterObject __instance, ref float __result)
        {
            if (__instance == null || !__instance.IsHero) return;
            int age = ApparentAge(__instance.HeroObject);
            if (age > 0) __result = age;
        }

        private static void HeroBodyPostfix(Hero __instance, ref BodyProperties __result)
        {
            int age = ApparentAge(__instance);
            if (age > 0) __result = WithAge(__result, age);
        }
    }
}
