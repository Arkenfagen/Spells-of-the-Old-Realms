using SandBox.Missions.MissionLogics.Hideout;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.AI
{

    internal sealed class SotorBossDuelTactics
    {

        internal const float DuelEvalInterval = 0.6f;
        private const float GuardRecheck = 1f;

        private const float EnemySearch = 80f;
        private const float HealBelow = 0.6f;
        private const int SummonBelow = 10;
        private const int BuffFrom = 3;
        private const float HoldPick = 2.5f;
        private const float ShunFor = 4f;

        private readonly Agent _agent;
        private bool? _hideout;
        private bool _active;
        private float _nextGuard;
        private float _pickedAt = -1f;
        private string _lastPickLine;
        private readonly System.Collections.Generic.Dictionary<AbstractAgentCastingBehavior, float> _shun =
            new System.Collections.Generic.Dictionary<AbstractAgentCastingBehavior, float>();
        private static readonly MBList<Agent> _scratch = new MBList<Agent>();

        public SotorBossDuelTactics(Agent agent)
        {
            _agent = agent;
        }

        public bool Tick(out bool started)
        {
            started = false;
            bool on;
            try
            {
                on = IsBossFight();
            }
            catch
            {
                on = false;
            }
            if (!on)
            {
                _active = false;
                return false;
            }
            if (!_active)
            {
                started = true;
                Begin();
            }
            _active = true;
            try
            {
                float now = Mission.Current.CurrentTime;
                if (now >= _nextGuard)
                {
                    _nextGuard = now + GuardRecheck;
                    Guard();
                }
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"BossDuel failed harmlessly: {ex.GetType().Name}: {ex.Message}");
            }
            return true;
        }

        private bool IsBossFight()
        {
            if (_agent == null || !_agent.IsActive() || _agent.Controller != AgentControllerType.AI) return false;
            if (!SotorRogueNecromancer.Is(_agent.Character) || _agent.CurrentWatchState != Agent.WatchState.Alarmed) return false;
            Mission mission = Mission.Current;
            if (mission == null) return false;
            if (_hideout == null)
            {
                _hideout = mission.GetMissionBehavior<HideoutMissionController>() != null
                           || mission.GetMissionBehavior<HideoutAmbushMissionController>() != null;
            }
            return _hideout == true;
        }

        private void Begin()
        {
            string formation = "kept his own";
            try
            {
                if (_agent.Formation == null && _agent.Team != null)
                {
                    Formation f = _agent.Team.GetFormation(FormationClass.Infantry);
                    if (f != null)
                    {
                        _agent.Formation = f;
                        f.SetMovementOrder(MovementOrder.MovementOrderCharge);
                        f.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                        formation = "joined his side's infantry, charging";
                    }
                    else
                    {
                        formation = "none to join";
                    }
                }
                foreach (Team team in Mission.Current.Teams)
                {
                    team?.QuerySystem?.Expire();
                }
            }
            catch (System.Exception ex)
            {
                formation = $"failed ({ex.GetType().Name}: {ex.Message})";
            }
            SotorLog.Info($"BossDuel: {_agent.Name} fights as the barrow's boss: guarding, casting; formation {formation}.");
        }

        internal AbstractAgentCastingBehavior Pick(System.Collections.Generic.List<IAgentBehavior> available,
            AbstractAgentCastingBehavior current)
        {
            float now = Mission.Current.CurrentTime;
            if (current != null && _pickedAt >= 0f && current.IsReadyToCast())
            {
                if (now - _pickedAt < HoldPick) return current;
                _shun[current] = now + ShunFor;
            }

            var ready = new System.Collections.Generic.List<AbstractAgentCastingBehavior>();
            foreach (var b in available)
            {
                if (!(b is AbstractAgentCastingBehavior cast) || cast is PreserveWindsAgentCastingBehavior
                    || cast is ArcaneConduitCastingBehavior) continue;
                if (_shun.TryGetValue(cast, out float until) && until > now) continue;
                if (cast.IsReadyToCast()) ready.Add(cast);
            }
            if (ready.Count == 0) return Picked(null, null, "nothing ready");

            Agent enemy = ClosestEnemy(EnemySearch, out float dist);
            TriggeredScripts.SummonHelper.CountLiveSummons(_agent, out int mine, out _);
            Agent champion = SotorChampionMissionLogic.ChampionOf(_agent);

            foreach (var b in ready)
            {
                if (!(b is ChampionCastingBehavior champ)) continue;
                var options = champ.CalculateUtility();
                if (options.Count > 0 && options[0].UtilityValue > 0f) return Picked(champ, options[0].Target, "his champion");
            }

            bool hurt = _agent.Health < _agent.HealthLimit * HealBelow;
            bool championHurt = champion != null && champion.IsActive() && champion.Health < champion.HealthLimit * HealBelow;
            if (hurt || championHurt)
            {
                foreach (var b in ready)
                {
                    if (b.AbilityTemplate.AbilityEffectType != AbilityEffectType.Heal) continue;
                    Agent at = hurt ? _agent : champion;
                    var t = TargetOn(at);
                    if (b.CanDeliverTo(t)) return Picked(b, t, hurt ? "a heal for himself" : "a heal for his champion");
                }
            }

            if (mine < SummonBelow)
            {
                var summons = ready.FindAll(b => b.AbilityTemplate.AbilityEffectType == AbilityEffectType.Summoning
                                                 && !(b is ChampionCastingBehavior));
                if (summons.Count > 0)
                {
                    var b = summons[MBRandom.RandomInt(summons.Count)];
                    return Picked(b, new Target { Formation = _agent.Formation, Agent = _agent }, $"more dead ({mine} stand)");
                }
            }

            if (enemy == null) return Picked(null, null, "no enemy in reach");

            var pool = new System.Collections.Generic.List<(AbstractAgentCastingBehavior b, Target t, int w, string why)>();
            foreach (var b in ready)
            {
                var type = b.AbilityTemplate.AbilityEffectType;
                var tt = b.AbilityTemplate.AbilityTargetType;
                if (type == AbilityEffectType.Summoning || type == AbilityEffectType.Heal) continue;
                bool friendly = tt == AbilityTargetType.AlliesInAOE || tt == AbilityTargetType.SingleAlly
                                || tt == AbilityTargetType.Self;
                if (type == AbilityEffectType.Augment && friendly)
                {
                    if (mine < BuffFrom) continue;
                    Agent front = DeadNearest(enemy);
                    if (front == null) continue;
                    var t = TargetOn(front);
                    if (b.CanDeliverTo(t)) pool.Add((b, t, 2, "a blessing on his dead"));
                    continue;
                }
                var at = TargetOn(enemy);
                if (!b.CanDeliverTo(at)) continue;
                pool.Add(type == AbilityEffectType.Hex ? (b, at, 2, "a curse on you") : (b, at, 3, "a spell at you"));
            }
            if (pool.Count == 0) return Picked(null, null, "nothing he can land from here");
            int total = 0;
            foreach (var p in pool) total += p.w;
            int roll = MBRandom.RandomInt(total);
            foreach (var p in pool)
            {
                roll -= p.w;
                if (roll < 0) return Picked(p.b, p.t, p.why);
            }
            return Picked(pool[0].b, pool[0].t, pool[0].why);
        }

        private AbstractAgentCastingBehavior Picked(AbstractAgentCastingBehavior b, Target t, string why)
        {
            _pickedAt = b == null ? -1f : Mission.Current.CurrentTime;
            if (b != null && t != null)
            {
                t.UtilityValue = 1f;
                b.CurrentTarget = t;
            }
            string line = $"BossDuel: {_agent.Name} - {(b == null ? "no spell" : b.AbilityTemplate.StringID)}: {why}.";
            if (line != _lastPickLine)
            {
                _lastPickLine = line;
                SotorLog.Info(line);
            }
            return b;
        }

        private static Target TargetOn(Agent agent) => new Target { Formation = agent?.Formation, Agent = agent };

        private Agent DeadNearest(Agent enemy)
        {
            Agent best = null;
            float bestD = float.MaxValue;
            foreach (Agent a in Mission.Current.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a == _agent) continue;
                if (!TriggeredScripts.SummonHelper.IsSummonOf(a, _agent)) continue;
                float d = a.Position.DistanceSquared(enemy.Position);
                if (d < bestD)
                {
                    bestD = d;
                    best = a;
                }
            }
            return best;
        }

        private void Guard() => Guard(_agent);

        internal static void Guard(Agent agent)
        {
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIBlockOnDecideAbility, 0.97f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIParryOnDecideAbility, 0.93f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIParryOnAttackAbility, 0.9f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIParryOnAttackingContinueAbility, 0.93f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIRealizeBlockingFromIncorrectSideAbility, 0.6f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AiRandomizedDefendDirectionChance, 0.1f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIDecideOnAttackChance, 0.15f);
            agent.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.AIAttackOnParryChance, 0.35f);
        }

        private Agent ClosestEnemy(float radius, out float distance)
        {
            distance = float.MaxValue;
            Agent best = null;
            _scratch.Clear();
            var found = Mission.Current.GetNearbyEnemyAgents(_agent.Position.AsVec2, radius, _agent.Team, _scratch);
            if (found == null) return null;
            foreach (Agent e in found)
            {
                if (e == null || !e.IsActive() || !e.IsHuman) continue;
                float d = e.Position.Distance(_agent.Position);
                if (d < distance)
                {
                    distance = d;
                    best = e;
                }
            }
            return best;
        }
    }
}
