using System;
using SOTOR.AbilitySystem.StatusEffects;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorVampireUpgrades
    {
        public const float FeralSpeed = 1.2f;
        public const float LingerSeconds = 3f;
        public const float SpreadRadius = 8f;
        public const float DreadKnightSeconds = 2f;
        public const string SwingStatusId = "sotor_vp2_swing_20";
        public const string WardStatusId = "sotor_vp2_redfury_ward";

        private static bool Open(Hero hero, string which) => hero != null && hero == Hero.MainHero && SotorMythicHooks.VampireUpgradeOpen(hero, which);

        public static bool Feral(Hero hero) => Open(hero, nameof(Feral));
        public static bool Martialle(Hero hero) => Open(hero, nameof(Martialle));
        public static bool MasterOfTheDead(Hero hero) => Open(hero, nameof(MasterOfTheDead));
        public static bool DreadKnight(Hero hero) => Open(hero, nameof(DreadKnight));
        public static bool AvatarOfDeath(Hero hero) => Open(hero, nameof(AvatarOfDeath));
        public static bool DoomRider(Hero hero) => Open(hero, nameof(DoomRider));
        public static bool GrandMaster(Hero hero) => Open(hero, nameof(GrandMaster));

        public static string Redirect(string effectId, Agent applier)
        {
            if (effectId == SotorRedFury.ResistStatusId && applier != null && AvatarOfDeath(applier.GetHero())) return WardStatusId;
            return effectId;
        }

        public static void AfterApply(Agent receiver, string effectId, Agent applier, float duration)
        {
            if (receiver == null || applier == null || receiver != applier) return;
            try
            {
                Hero hero = applier.GetHero();
                if (hero == null || hero != Hero.MainHero) return;
                bool fury = effectId == SotorRedFury.DamageStatusId || effectId == SotorRedFury.ResistStatusId || effectId == WardStatusId;
                if (fury)
                {
                    if (effectId == SotorRedFury.DamageStatusId && AvatarOfDeath(hero)) RunOn(receiver, SwingStatusId, applier, duration);
                    if (DoomRider(hero)) Share(applier, effectId, duration);
                }
                else if (effectId == SotorMythicPowers.MistHealStatusId && MasterOfTheDead(hero) && SotorMistFormScript.IsInMist(applier))
                {
                    Share(applier, effectId, duration);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire upgrades: after {effectId} failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Share(Agent caster, string effectId, float duration)
        {
            var mission = Mission.Current;
            if (mission == null || caster.Team == null) return;
            Vec3 at = caster.Position;
            float r2 = SpreadRadius * SpreadRadius;
            foreach (Agent a in mission.Agents)
            {
                if (a == null || a == caster || !a.IsActive() || !a.IsHuman || a.Team == null) continue;
                if (a.Team != caster.Team && !a.Team.IsFriendOf(caster.Team)) continue;
                if (a.Position.DistanceSquared(at) > r2) continue;
                RunOn(a, effectId, caster, duration);
            }
        }

        private static void RunOn(Agent agent, string effectId, Agent applier, float duration)
            => agent?.GetComponent<StatusEffectComponent>()?.RunStatusEffect(effectId, applier, duration, false);

        public static void OnMistLanded(Agent caster)
        {
            try
            {
                if (caster == null || !caster.IsActive() || !Martialle(caster.GetHero())) return;
                var effects = caster.GetComponent<StatusEffectComponent>();
                if (effects == null) return;
                effects.RunStatusEffect(SotorMythicPowers.MistHealStatusId, caster, LingerSeconds, false);
                effects.RunStatusEffect(SotorMythicPowers.MistWindsStatusId, caster, LingerSeconds, false);
                effects.RunStatusEffect(SwingStatusId, caster, LingerSeconds, false);
                SotorLog.Info($"Vampire upgrades: Martialle, the mist's healing lingers {LingerSeconds:0}s with +20% swing speed.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire upgrades: Martialle failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static string SpellbookValue(Hero hero, string power)
        {
            var parts = new System.Collections.Generic.List<string>();
            void Add(string id, string name = null, object value = null, string name2 = null, object value2 = null)
            {
                var t = SotorText.GetObject(id);
                if (name != null) t.SetTextVariable(name, value?.ToString());
                if (name2 != null) t.SetTextVariable(name2, value2?.ToString());
                parts.Add(t.ToString().Replace(' ', ' '));
            }
            int swingPct = 20;
            if (power == SotorPowers.MistForm)
            {
                Add("sotor_vp2_sb_mist_base", "SEC", (int)Math.Floor(SotorMythicPowers.MistDurationFor(SotorMythicPowers.MistStepsFor(hero))));
                if (Feral(hero)) Add("sotor_vp2_sb_mist_feral", "PCT", (int)Math.Round((FeralSpeed - 1f) * 100f));
                if (Martialle(hero)) Add("sotor_vp2_sb_mist_martialle", "SEC", (int)LingerSeconds);
                if (MasterOfTheDead(hero)) Add("sotor_vp2_sb_mist_masterdead", "M", (int)SpreadRadius);
            }
            else if (power == SotorPowers.RedFury)
            {
                Add("sotor_vp2_sb_fury_base", "KILLS", SotorRedFury.KillsToCharge);
                if (DreadKnight(hero)) Add("sotor_vp2_sb_fury_dread", "SEC", (int)DreadKnightSeconds);
                if (AvatarOfDeath(hero)) Add("sotor_vp2_sb_fury_avatar", "PCT", swingPct);
                if (DoomRider(hero)) Add("sotor_vp2_sb_fury_doom", "M", (int)SpreadRadius);
            }
            return string.Join(" · ", parts);
        }
    }
}
