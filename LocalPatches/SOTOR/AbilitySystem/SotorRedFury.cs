using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using SOTOR.Extensions;

namespace SOTOR.AbilitySystem
{

    public static class SotorRedFury
    {
        public const string AbilityId = SotorPowers.RedFury;
        public const string FlagKey = "bp_red_fury";
        public const string DamageStatusId = "redfury_effect_dmg";
        public const string ResistStatusId = "redfury_effect_res";

        public const float DamageBase = 0.45f;
        public const float ResistBase = 0.10f;
        public const float PerSkillPoint = 0.0005f;

        public const int MaxCharge = 10;
        public const float ChargePerKill = MaxCharge / 5f;
        public static int KillsToCharge => (int)Math.Ceiling(MaxCharge / ChargePerKill);

        private static Mission _mission;
        private static readonly Dictionary<int, float> _charge = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> _activeUntil = new Dictionary<int, float>();

        private static readonly SkillObject[] MeleeSkills = { DefaultSkills.OneHanded, DefaultSkills.TwoHanded, DefaultSkills.Polearm };

        private static void Sync()
        {
            if (_mission == Mission.Current) return;
            _mission = Mission.Current;
            _charge.Clear();
            _activeUntil.Clear();
            _baseUntil.Clear();
            _nextTick = 0f;
        }

        public static float ChargeOf(Agent agent)
        {
            if (agent == null || Mission.Current == null) return 0f;
            Sync();
            return _charge.TryGetValue(agent.Index, out float c) ? c : 0f;
        }

        public static bool IsCharged(Agent agent) => ChargeOf(agent) >= MaxCharge - 0.001f;

        public static bool IsActive(Agent agent)
        {
            if (agent == null || Mission.Current == null) return false;
            Sync();
            return _activeUntil.TryGetValue(agent.Index, out float until) && Mission.Current.CurrentTime < until;
        }

        public static int KillsLeft(Agent agent) => Math.Max(0, (int)Math.Ceiling((MaxCharge - ChargeOf(agent)) / ChargePerKill - 0.001f));

        public static TextObject NotChargedReason(Agent agent)
        {
            var t = SotorText.GetObject("sotor_vp2_red_fury_not_charged");
            t.SetTextVariable("KILLS", KillsLeft(agent));
            return t;
        }

        private static readonly Dictionary<int, float> _baseUntil = new Dictionary<int, float>();
        private static float _nextTick;

        public static void Tick()
        {
            try
            {
                Agent main = Agent.Main;
                var mission = Mission.Current;
                if (main == null || mission == null || !main.IsActive() || !IsActive(main)) return;
                if (!_baseUntil.TryGetValue(main.Index, out float baseUntil) || mission.CurrentTime < baseUntil - 0.3f) return;
                if (mission.CurrentTime < _nextTick) return;
                _nextTick = mission.CurrentTime + 1f;
                var effects = main.GetComponent<StatusEffects.StatusEffectComponent>();
                if (effects == null) return;
                effects.RunStatusEffect(DamageStatusId, main, 2.1f, false);
                effects.RunStatusEffect(ResistStatusId, main, 2.1f, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"RedFury: the tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void NoteCast(Agent caster, float duration)
        {
            if (caster == null || Mission.Current == null) return;
            Sync();
            _charge[caster.Index] = 0f;
            _activeUntil[caster.Index] = Mission.Current.CurrentTime + Math.Max(0f, duration);
            _baseUntil[caster.Index] = Mission.Current.CurrentTime + Math.Max(0f, duration);
            SotorLog.Info($"RedFury: '{caster.Name}' burns for {duration:0.#}s (melee damage +{DamageFor(caster) * 100f:0.#}%, "
                          + $"melee resistance +{ResistFor(caster) * 100f:0.#}%); charge emptied.");
        }

        public static void OnAgentRemoved(Agent affected, Agent affector, AgentState state)
        {
            try
            {
                if (affected == null || affector == null || Mission.Current == null) return;
                if (state != AgentState.Killed && state != AgentState.Unconscious) return;
                if (affected.IsMount || affector.IsMount || !affector.IsHero || !affected.IsEnemyOf(affector)) return;
                Agent main = Agent.Main;
                if (main == null || !main.IsActive()) return;
                if (affector != main && !BelongsToMainParty(affector)) return;
                if (!Knows(main)) return;
                if (IsActive(main))
                {

                    if (SotorVampireUpgrades.DreadKnight(main.GetHero()))
                    {
                        Sync();
                        _activeUntil[main.Index] += SotorVampireUpgrades.DreadKnightSeconds;
                        SotorLog.Info($"RedFury: Dread Knight, '{affected.Name}' fell; it burns {SotorVampireUpgrades.DreadKnightSeconds:0}s longer.");
                    }
                    return;
                }
                Sync();
                float before = ChargeOf(main);
                if (before >= MaxCharge) return;
                float after = Math.Min(MaxCharge, before + ChargePerKill);
                _charge[main.Index] = after;
                SotorLog.Info($"RedFury: '{affector.Name}' took down '{affected.Name}': charge {before:0}/{MaxCharge} -> {after:0}/{MaxCharge}.");
                if (after >= MaxCharge)
                {
                    InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_vp2_red_fury_ready"), Color.FromUint(0xFFD23C3C)));
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"RedFury: charge failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool BelongsToMainParty(Agent agent)
        {
            try
            {
                var party = agent?.Origin?.BattleCombatant as PartyBase;
                return party != null && party == PartyBase.MainParty;
            }
            catch
            {
                return false;
            }
        }

        private static bool Knows(Agent agent)
        {
            var known = agent?.GetComponent<AbilityComponent>()?.KnownAbilitySystem;
            if (known == null) return false;
            foreach (var a in known)
            {
                if (a != null && a.StringID == AbilityId) return true;
            }
            return false;
        }

        public static bool IsRedFuryStatus(string statusId) => statusId == DamageStatusId || statusId == ResistStatusId
                                                               || statusId == SotorVampireUpgrades.WardStatusId;

        public static float DamageFor(Agent agent) => DamageBase + SkillBonusFor(agent);

        public static float ResistFor(Agent agent) => ResistBase + SkillBonusFor(agent);

        public static float ValueFor(string statusId, Agent applier) =>
            statusId == ResistStatusId || statusId == SotorVampireUpgrades.WardStatusId ? ResistFor(applier) : DamageFor(applier);

        public static float SkillBonusFor(Agent agent) => SkillBonusFor(agent?.GetHero());

        public static float SkillBonusFor(Hero hero)
        {
            if (hero == null) return 0f;
            try
            {
                return hero.GetSkillValue(DefaultSkills.Athletics) * PerSkillPoint;
            }
            catch
            {
                return 0f;
            }
        }
    }
}
