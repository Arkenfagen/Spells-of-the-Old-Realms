using System.Collections.Generic;
using SOTOR.AbilitySystem.AI;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorWitchHunterCasters
    {
        public const string HealingHand = "HealingHand";
        public const string CometOfSigmar = "CometOfSigmar";
        public const string ArmourOfRighteousness = "ArmourOfRighteousness";
        public const string Vanquish = "Vanquish";

        private static readonly string[] InquisitorPrayers = { HealingHand, CometOfSigmar, ArmourOfRighteousness, Vanquish };
        private static readonly string[] HalderPrayers = { HealingHand, CometOfSigmar, ArmourOfRighteousness, Vanquish };

        private static readonly List<string> PriestAttributes = new List<string> { "AbilityUser" };

        private static readonly HashSet<string> _logged = new HashSet<string>();

        public static bool IsCaster(BasicCharacterObject character) =>
            character?.StringId == SotorWitchHunters.InquisitorId || character?.StringId == SotorWitchHunters.HalderId;

        public static List<string> AbilitiesFor(Agent agent)
        {
            var character = agent?.Character;
            if (!IsCaster(character)) return null;
            var wanted = character.StringId == SotorWitchHunters.HalderId ? HalderPrayers : InquisitorPrayers;
            var list = new List<string>(wanted.Length);
            var missing = new List<string>();
            foreach (var id in wanted)
            {
                if (AbilityFactory.GetTemplate(id) != null) list.Add(id);
                else missing.Add(id);
            }
            if (_logged.Add(character.StringId))
            {
                SotorLog.Info($"WitchHunterCasters: {character.StringId} prays [{string.Join(", ", list)}]"
                              + (missing.Count > 0 ? $"; MISSING templates [{string.Join(", ", missing)}]" : "") + ".");
            }
            return list;
        }

        public static List<string> AttributesFor(Agent agent)
        {
            return IsCaster(agent?.Character) ? new List<string>(PriestAttributes) : null;
        }
    }
}

namespace SOTOR.AbilitySystem.AI
{

    internal sealed class SotorWitchHunterFightTactics
    {
        internal const float EvalEvery = SotorBossDuelTactics.DuelEvalInterval;
        private const float MeleeReach = 6f;
        private const float HurtBelow = 0.6f;
        private const float EnemySearch = 60f;
        private const float CometMinRange = 6f;
        private const int MinMenFighting = 2;
        private const float HoldPick = 2.5f;
        private const float ShunFor = 4f;

        private readonly Agent _agent;
        private float _pickedAt = -1f;
        private string _lastPickLine;
        private bool _started, _cometOpened;
        private readonly Dictionary<AbstractAgentCastingBehavior, float> _shun = new Dictionary<AbstractAgentCastingBehavior, float>();
        private static readonly MBList<Agent> _scratch = new MBList<Agent>();
        private static readonly MBList<Agent> _scratch2 = new MBList<Agent>();

        public SotorWitchHunterFightTactics(Agent agent)
        {
            _agent = agent;
        }

        public static bool IsHim(Agent agent) => agent != null && SotorWitchHunterCasters.IsCaster(agent.Character);

        public bool Tick()
        {
            try
            {
                Mission mission = Mission.Current;
                if (mission == null || _agent == null || !_agent.IsActive() || _agent.Controller != AgentControllerType.AI) return false;
                if (mission.Mode == MissionMode.Stealth && _agent.CurrentWatchState != Agent.WatchState.Alarmed) return false;

                if (mission.Mode == MissionMode.CutScene) return false;
                if (mission.PlayerTeam != null && _agent.Team != null && _agent.Team != mission.PlayerTeam
                    && !_agent.Team.IsEnemyOf(mission.PlayerTeam)) return false;

                if (mission.Mode != MissionMode.Battle && mission.Mode != MissionMode.Stealth) return false;
                if (SotorMythicHooks.BansMagic(mission)) return false;
                if (!_started)
                {
                    _started = true;
                    SotorLog.Info($"WitchHunterFight: {_agent.Name} fights with steel and prays by rule (no caster movement).");
                }
                return true;
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"WitchHunterFight failed harmlessly: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        internal AbstractAgentCastingBehavior Pick(List<IAgentBehavior> available, AbstractAgentCastingBehavior current)
        {
            try
            {
                return PickCore(available, current);
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"WitchHunterFight pick failed harmlessly: {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        private AbstractAgentCastingBehavior PickCore(List<IAgentBehavior> available, AbstractAgentCastingBehavior current)
        {
            float now = Mission.Current.CurrentTime;
            if (current != null && _pickedAt >= 0f && current.IsReadyToCast())
            {
                if (now - _pickedAt < HoldPick) return current;
                _shun[current] = now + ShunFor;
            }

            var ready = new List<AbstractAgentCastingBehavior>();
            if (available != null)
            {
                foreach (var b in available)
                {
                    if (!(b is AbstractAgentCastingBehavior cast) || cast is PreserveWindsAgentCastingBehavior) continue;

                    if (!_cometOpened && IsMissile(cast) && !cast.IsReadyToCast()) _cometOpened = true;
                    if (_shun.TryGetValue(cast, out float until) && until > now) continue;
                    if (cast.IsReadyToCast()) ready.Add(cast);
                }
            }
            if (ready.Count == 0) return Picked(null, null, "nothing ready");

            Agent enemy = ClosestEnemy(_agent.Position, EnemySearch, out float dist);
            bool hurt = _agent.Health < _agent.HealthLimit * HurtBelow;
            bool inMelee = enemy != null && dist <= MeleeReach;

            if (!_cometOpened)
            {
                foreach (var b in ready)
                {
                    if (!IsMissile(b)) continue;
                    Agent far = ClosestEnemyBeyond(_agent.Position, CometMinRange, b.AbilityTemplate.MaxDistance, out float farDist);
                    if (far == null) break;
                    var t = new Target { Agent = far };
                    if (b.CanDeliverTo(t)) return Picked(b, t, $"his opener, the comet at {far.Name} ({farDist:0} m)");
                }
            }

            foreach (var b in ready)
            {
                if (b.AbilityTemplate.AbilityEffectType != AbilityEffectType.Heal) continue;
                if (hurt)
                {
                    var self = TargetOn(_agent);
                    if (b.CanDeliverTo(self)) return Picked(b, self, $"healing himself ({_agent.Health:0}/{_agent.HealthLimit:0})");
                }
                Agent ally = MostHurtAlly(b.AbilityTemplate.MaxDistance);
                if (ally != null)
                {
                    var t = TargetOn(ally);
                    if (b.CanDeliverTo(t)) return Picked(b, t, $"healing {ally.Name} ({ally.Health:0}/{ally.HealthLimit:0})");
                }
            }

            foreach (var b in ready)
            {
                var template = b.AbilityTemplate;
                if (template.AbilityEffectType != AbilityEffectType.Augment) continue;
                bool friendly = template.AbilityTargetType == AbilityTargetType.AlliesInAOE
                                || template.AbilityTargetType == AbilityTargetType.SingleAlly
                                || template.AbilityTargetType == AbilityTargetType.Self;
                if (!friendly) continue;
                string why = inMelee ? $"{enemy.Name} at {dist:0.0} m"
                    : hurt ? "he is hurt"
                    : MenFighting(AgentCastingBehaviorConfiguration.BlastRadiusOf(b)) >= MinMenFighting ? "his men are in melee"
                    : null;
                if (why == null) continue;
                var self = TargetOn(_agent);
                if (b.CanDeliverTo(self)) return Picked(b, self, why);
            }

            foreach (var b in ready)
            {
                if (!IsMissile(b)) continue;
                Agent far = ClosestEnemyBeyond(_agent.Position, CometMinRange, b.AbilityTemplate.MaxDistance, out float farDist);
                if (far == null) break;
                var t = new Target { Agent = far };
                if (b.CanDeliverTo(t)) return Picked(b, t, $"the comet at {far.Name} ({farDist:0} m)");
            }

            return Picked(null, null, enemy == null ? "no enemy near" : "nothing to pray for yet");
        }

        private AbstractAgentCastingBehavior Picked(AbstractAgentCastingBehavior b, Target t, string why)
        {
            _pickedAt = b == null ? -1f : Mission.Current.CurrentTime;
            if (b != null && t != null)
            {
                t.UtilityValue = 1f;
                b.CurrentTarget = t;
            }
            string line = $"WitchHunterFight: {_agent.Name} - {(b == null ? "no prayer" : b.AbilityTemplate.StringID)}: {why}.";

            string key = b == null ? "none:" + why : b.AbilityTemplate.StringID;
            if (key != _lastPickLine)
            {
                _lastPickLine = key;
                SotorLog.Info(line);
            }
            return b;
        }

        private static Target TargetOn(Agent agent) => new Target { Formation = agent?.Formation, Agent = agent };

        private Agent ClosestEnemy(Vec3 at, float radius, out float distance)
        {
            distance = float.MaxValue;
            Agent best = null;
            if (_agent.Team == null) return null;
            _scratch.Clear();
            var found = Mission.Current.GetNearbyEnemyAgents(at.AsVec2, radius, _agent.Team, _scratch);
            if (found == null) return null;
            foreach (Agent e in found)
            {
                if (e == null || !e.IsActive() || !e.IsHuman) continue;
                float d = e.Position.Distance(at);
                if (d < distance)
                {
                    distance = d;
                    best = e;
                }
            }
            return best;
        }

        private static bool IsMissile(AbstractAgentCastingBehavior b)
        {
            var type = b?.AbilityTemplate?.AbilityEffectType;
            return type == AbilityEffectType.Missile || type == AbilityEffectType.SeekerMissile;
        }

        private Agent ClosestEnemyBeyond(Vec3 at, float min, float max, out float distance)
        {
            distance = float.MaxValue;
            Agent best = null;
            if (_agent.Team == null || max <= min) return null;
            _scratch.Clear();
            var found = Mission.Current.GetNearbyEnemyAgents(at.AsVec2, max, _agent.Team, _scratch);
            if (found == null) return null;
            foreach (Agent e in found)
            {
                if (e == null || !e.IsActive() || !e.IsHuman) continue;
                float d = e.Position.Distance(at);
                if (d >= min && d <= max && d < distance)
                {
                    distance = d;
                    best = e;
                }
            }
            return best;
        }

        private Agent MostHurtAlly(float reach)
        {
            if (_agent.Team == null || reach <= 0f) return null;
            _scratch.Clear();
            var found = Mission.Current.GetNearbyAllyAgents(_agent.Position.AsVec2, reach, _agent.Team, _scratch);
            if (found == null) return null;
            Agent best = null;
            float bestShare = HurtBelow;
            foreach (Agent a in found)
            {
                if (a == null || a == _agent || !a.IsActive() || !a.IsHuman || a.HealthLimit <= 0f) continue;
                float share = a.Health / a.HealthLimit;
                if (share < bestShare)
                {
                    bestShare = share;
                    best = a;
                }
            }
            return best;
        }

        private int MenFighting(float radius)
        {
            if (_agent.Team == null) return 0;
            if (radius <= 0f) radius = MeleeReach;
            _scratch.Clear();
            var found = Mission.Current.GetNearbyAllyAgents(_agent.Position.AsVec2, radius, _agent.Team, _scratch);
            if (found == null) return 0;
            int n = 0;
            foreach (Agent a in found)
            {
                if (a == null || a == _agent || !a.IsActive() || !a.IsHuman) continue;
                _scratch2.Clear();
                var near = Mission.Current.GetNearbyEnemyAgents(a.Position.AsVec2, MeleeReach, _agent.Team, _scratch2);
                if (near == null) continue;
                foreach (Agent e in near)
                {
                    if (e != null && e.IsActive() && e.IsHuman)
                    {
                        n++;
                        break;
                    }
                }
                if (n >= MinMenFighting) break;
            }
            return n;
        }
    }
}
