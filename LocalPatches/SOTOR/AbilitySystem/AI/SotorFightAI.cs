using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem.StatusEffects;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.AI
{

    public static class SotorFightAI
    {

        public const float FightWindow = 10f;

        public const float HurtBelow = 0.7f;

        public const int MinMenForArea = 3;

        public const int AreaSaturation = 6;

        private const int MaxCentres = 16;
        private const float SpotMemoSeconds = 0.35f;

        private struct Memo
        {
            public Spot Spot;
            public float Time;
        }

        private static readonly Dictionary<long, Memo> _memo = new Dictionary<long, Memo>();
        private static readonly List<TaleWorlds.Library.Vec2> _positions = new List<TaleWorlds.Library.Vec2>();

        public static void Clear()
        {
            _memo.Clear();
            _teamMelee.Clear();
            _scratch.Clear();
            _positions.Clear();
        }

        [Flags]
        public enum Role
        {
            None = 0,
            Swinging = 1,
            HitInMelee = 2,
            Shooting = 4,
            UnderFire = 8,
            Any = Swinging | HitInMelee | Shooting | UnderFire,
        }

        public sealed class Need
        {
            public bool Gated;
            public bool Heal;
            public Role Counts;
            public string Describe = "";
        }

        private static readonly Need NotGated = new Need { Gated = false, Describe = "not gated" };
        private static readonly Dictionary<string, Need> _needs = new Dictionary<string, Need>();
        private static readonly List<Agent> _scratch = new List<Agent>();

        public static Role RoleOf(Agent agent, float now)
        {
            if (agent == null || !agent.IsActive() || !agent.IsHuman) return Role.None;
            Role role = Role.None;

#if BL13 || BL14
            if (now - agent.LastMeleeAttackTime < FightWindow) role |= Role.Swinging;
            if (now - agent.LastMeleeHitTime < FightWindow) role |= Role.HitInMelee;
            if (now - agent.LastRangedAttackTime < FightWindow) role |= Role.Shooting;
            if (now - agent.LastRangedHitTime < FightWindow) role |= Role.UnderFire;
#else
            if (now - agent.LastMeleeHitTime < FightWindow) role |= Role.Swinging;
            if (now - agent.LastRecievedMeleeHitTime < FightWindow) role |= Role.HitInMelee;
            if (now - agent.LastRangedHitTime < FightWindow) role |= Role.Shooting;
            if (now - agent.LastRecievedRangedHitTime < FightWindow) role |= Role.UnderFire;
#endif
            return role;
        }

        public static bool Qualifies(Agent agent, Need need)
        {
            return Qualifies(agent, need, Mission.Current?.CurrentTime ?? 0f);
        }

        private static bool Qualifies(Agent agent, Need need, float now)
        {
            if (agent == null || !agent.IsActive() || !agent.IsHuman) return false;
            if (need.Heal) return agent.HealthLimit > 0f && agent.Health < agent.HealthLimit * HurtBelow;
            return (RoleOf(agent, now) & need.Counts) != 0;
        }

        private static readonly Dictionary<int, KeyValuePair<float, int>> _teamMelee = new Dictionary<int, KeyValuePair<float, int>>();

        public static int MenInMelee(Team team)
        {
            var mission = Mission.Current;
            if (team == null || mission == null) return 0;
            float now = mission.CurrentTime;
            if (_teamMelee.TryGetValue(team.TeamIndex, out var cached) && now - cached.Key >= 0f && now - cached.Key < 1f)
            {
                return cached.Value;
            }
            int n = 0;
            foreach (Agent agent in team.ActiveAgents)
            {
                if ((RoleOf(agent, now) & (Role.Swinging | Role.HitInMelee)) != 0) n++;
            }
            _teamMelee[team.TeamIndex] = new KeyValuePair<float, int>(now, n);
            return n;
        }

        public static Need NeedOf(AbilityTemplate template)
        {
            if (template?.StringID == null) return NotGated;
            if (_needs.TryGetValue(template.StringID, out var known)) return known;
            Need need;
            try
            {
                need = Classify(template);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"FightAI: could not read what {template.StringID} is for ({ex.GetType().Name}); left ungated.");
                need = NotGated;
            }
            _needs[template.StringID] = need;
            SotorLog.Debug($"FightAI: {template.StringID} is {need.Describe}.");
            return need;
        }

        private static Need Classify(AbilityTemplate template)
        {
            var type = template.AbilityEffectType;
            if (type != AbilityEffectType.Augment && type != AbilityEffectType.Heal && type != AbilityEffectType.Hex) return NotGated;

            if (template.StringID == SotorArcaneConduitHelper.AbilityId
                || template.StringID == SotorNecromanticChampionHelper.AbilityId) return NotGated;

            var effect = string.IsNullOrEmpty(template.TriggeredEffectID) ? null : TriggeredEffectManager.GetTemplate(template.TriggeredEffectID);
            var statuses = effect?.ImbuedStatusEffects == null
                ? new List<StatusEffectTemplate>()
                : StatusEffectManager.GetStatusEffectTemplatesWithIds(effect.ImbuedStatusEffects) ?? new List<StatusEffectTemplate>();

            bool hex = type == AbilityEffectType.Hex;
            if (hex)
            {
                bool damages = (effect != null && effect.DamageAmount > 0)
                               || statuses.Exists(s => s != null && s.Type == StatusEffectTemplate.EffectType.DamageOverTime);
                if (damages) return new Need { Gated = false, Describe = "a damaging hex, scored like an attack spell (not gated)" };
            }

            if (type == AbilityEffectType.Heal)
            {
                return new Need { Gated = true, Heal = true, Describe = $"a heal, for men under {HurtBelow * 100f:0}% health" };
            }

            Role counts = Role.None;
            foreach (var status in statuses)
            {
                if (status != null) counts |= RolesFor(status);
            }

            if (counts == Role.None) counts = Role.Any;
            return new Need
            {
                Gated = true,
                Counts = counts,
                Describe = $"{(hex ? "a debuff hex, for enemies" : "a buff, for men")} {DescribeRoles(counts)}",
            };
        }

        private static Role RolesFor(StatusEffectTemplate status)
        {
            switch (status.Type)
            {
                case StatusEffectTemplate.EffectType.DamageAmplification:
                case StatusEffectTemplate.EffectType.AttackSpeedManipulation:
                case StatusEffectTemplate.EffectType.ReloadSpeedManipulation:
                case StatusEffectTemplate.EffectType.LanceSteadiness:
                    return ByAttackType(status.AttackTypeMask, Role.Swinging, Role.Shooting);
                case StatusEffectTemplate.EffectType.Resistance:
                case StatusEffectTemplate.EffectType.TemporaryAttributeOnly:
                    return ByAttackType(status.AttackTypeMask, Role.Swinging | Role.HitInMelee, Role.UnderFire);
                case StatusEffectTemplate.EffectType.MovementManipulation:
                    return Role.Any;
                default:
                    return Role.None;
            }
        }

        private static Role ByAttackType(AttackTypeMask mask, Role melee, Role ranged)
        {
            Role role = Role.None;
            if ((mask & AttackTypeMask.Melee) != 0) role |= melee;
            if ((mask & AttackTypeMask.Ranged) != 0) role |= ranged;
            return role;
        }

        private static string DescribeRoles(Role role)
        {
            var parts = new List<string>();
            if ((role & Role.Swinging) != 0) parts.Add("swinging");
            if ((role & Role.HitInMelee) != 0) parts.Add("hit in melee");
            if ((role & Role.Shooting) != 0) parts.Add("shooting");
            if ((role & Role.UnderFire) != 0) parts.Add("being shot");
            return string.Join(" / ", parts);
        }

        public struct Spot
        {
            public Agent Center;
            public int Count;
        }

        public static Spot BestSpot(Formation formation, Need need, float radius)
        {
            var spot = new Spot();
            var mission = Mission.Current;
            if (formation == null || mission == null || need == null) return spot;
            float now = mission.CurrentTime;

            long key = ((long)(formation.Team?.TeamIndex ?? 0) << 40) ^ ((long)formation.Index << 32)
                       ^ ((long)((int)need.Counts | (need.Heal ? 16 : 0)) << 24) ^ (long)(radius * 10f);
            if (_memo.TryGetValue(key, out var memo))
            {
                float age = now - memo.Time;
                if (age >= 0f && age < SpotMemoSeconds && (memo.Spot.Center == null || memo.Spot.Center.IsActive()))
                {
                    return memo.Spot;
                }
            }

            _scratch.Clear();
            _positions.Clear();
            formation.ApplyActionOnEachUnit(agent =>
            {
                if (Qualifies(agent, need, now))
                {
                    _scratch.Add(agent);
                    _positions.Add(agent.Position.AsVec2);
                }
            });
            if (_scratch.Count > 0 && radius <= 0f)
            {
                spot.Center = _scratch[0];
                spot.Count = 1;
            }
            else if (_scratch.Count > 0)
            {
                float r2 = radius * radius;
                int step = Math.Max(1, _scratch.Count / MaxCentres);
                for (int i = 0; i < _scratch.Count; i += step)
                {
                    var at = _positions[i];
                    int n = 0;
                    for (int j = 0; j < _positions.Count; j++)
                    {
                        if (_positions[j].DistanceSquared(at) <= r2) n++;
                    }
                    if (n > spot.Count)
                    {
                        spot.Count = n;
                        spot.Center = _scratch[i];
                    }
                }
            }
            if (_memo.Count > 256) _memo.Clear();
            _memo[key] = new Memo { Spot = spot, Time = now };
            _scratch.Clear();
            _positions.Clear();
            return spot;
        }
    }
}
