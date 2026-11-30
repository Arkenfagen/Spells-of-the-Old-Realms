using System.Collections.Generic;
using System.Linq;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.AI
{

    public class WizardAIComponent : HumanAIComponent
    {
        private const float EvalInterval = 3f;

        private float _dtSinceLastOccasional;

        public AbstractAgentCastingBehavior CurrentCastingBehavior;

        private List<IAgentBehavior> _availableCastingBehaviors;

        public List<IAgentBehavior> AvailableCastingBehaviors => _availableCastingBehaviors
            ?? (_availableCastingBehaviors = AgentCastingBehaviorConfiguration.PrepareCastingBehaviors(Agent)
                .Cast<IAgentBehavior>().ToList());

        public WizardAIComponent(Agent agent)
            : base(agent)
        {
            _dtSinceLastOccasional = (agent.Index % 30) / 30f * EvalInterval;

            var existing = agent.Components.OfType<HumanAIComponent>().Where(c => !ReferenceEquals(c, this)).ToList();
            foreach (var component in existing)
            {
                agent.RemoveComponent(component);
            }
        }

        private SotorBossDuelTactics _duel;

        private SotorLichFightTactics _lich;
        private bool _lichChecked;

        private SotorWitchHunterFightTactics _priest;
        private bool _priestChecked;

        private static bool InTruce(Team team)
        {
            var mission = Mission.Current;
            if (mission == null || team == null) return false;
            foreach (Team other in mission.Teams)
            {
                if (other == null || other == team || !other.IsValid || other.ActiveAgents.Count == 0) continue;
                if (team.IsEnemyOf(other)) return false;
            }
            return true;
        }

        public override void OnTick(float dt)
        {
            if (Agent.IsPaused)
            {
                return;
            }

            if (Agent.Team == null || !Agent.Team.IsValid || InTruce(Agent.Team))
            {
                if (CurrentCastingBehavior != null)
                {
                    CurrentCastingBehavior.Terminate();
                    CurrentCastingBehavior.TacticalBehavior?.Terminate();
                    CurrentCastingBehavior = null;
                }
                return;
            }

            if (!_priestChecked)
            {
                _priestChecked = true;
                if (SotorWitchHunterFightTactics.IsHim(Agent)) _priest = new SotorWitchHunterFightTactics(Agent);
            }
            if (_priest != null)
            {
                TickPriest(dt);
                return;
            }

            if (_duel == null) _duel = new SotorBossDuelTactics(Agent);
            bool duel = _duel.Tick(out bool duelStarted);
            if (duelStarted)
            {
                CurrentCastingBehavior?.Terminate();
                CurrentCastingBehavior?.TacticalBehavior?.Terminate();
                CurrentCastingBehavior = null;
                _availableCastingBehaviors = null;
                _dtSinceLastOccasional = SotorBossDuelTactics.DuelEvalInterval;
            }

            if (!_lichChecked)
            {
                _lichChecked = true;
                if (SotorLichFightTactics.IsHim(Agent)) _lich = new SotorLichFightTactics(Agent);
            }
            bool lichFight = _lich != null && _lich.Tick();

            _dtSinceLastOccasional += dt;
            if (_dtSinceLastOccasional >= (duel ? SotorBossDuelTactics.DuelEvalInterval
                    : lichFight ? _lich.EvalEvery : EvalInterval))
            {
                if (duel)
                {

                    _dtSinceLastOccasional = 0f;
                    var picked = _duel.Pick(AvailableCastingBehaviors, CurrentCastingBehavior);
                    if (picked != CurrentCastingBehavior) CurrentCastingBehavior?.Terminate();
                    CurrentCastingBehavior = picked;
                }
                else if (lichFight)
                {

                    _dtSinceLastOccasional = 0f;
                    CurrentCastingBehavior = DetermineBehavior(_lich.Filter(AvailableCastingBehaviors, CurrentCastingBehavior),
                        CurrentCastingBehavior);
                    _lich.NotePick(CurrentCastingBehavior);
                }
                else
                {
                    TickOccasionally();
                }
            }

            var firingOrder = Agent?.Formation?.FiringOrder;
            if (firingOrder.HasValue && firingOrder.Value.OrderType == OrderType.HoldFire)
            {
                CurrentCastingBehavior?.Terminate();
                CurrentCastingBehavior?.TacticalBehavior?.Terminate();
                return;
            }

            SotorAimDiagnostics.LogCombatPosture(Agent, CurrentCastingBehavior);

            CurrentCastingBehavior?.TacticalBehavior?.Execute();
            CurrentCastingBehavior?.Execute();
        }

        private void TickPriest(float dt)
        {
            if (!_priest.Tick())
            {
                if (CurrentCastingBehavior != null)
                {
                    CurrentCastingBehavior.Terminate();
                    CurrentCastingBehavior = null;
                }
                return;
            }
            _dtSinceLastOccasional += dt;
            if (_dtSinceLastOccasional >= SotorWitchHunterFightTactics.EvalEvery)
            {
                _dtSinceLastOccasional = 0f;
                var picked = _priest.Pick(AvailableCastingBehaviors, CurrentCastingBehavior);
                if (picked != CurrentCastingBehavior) CurrentCastingBehavior?.Terminate();
                CurrentCastingBehavior = picked;
            }
            CurrentCastingBehavior?.Execute();
        }

        private void TickOccasionally()
        {
            _dtSinceLastOccasional = 0f;
            CurrentCastingBehavior = DetermineBehavior(AvailableCastingBehaviors, CurrentCastingBehavior);
        }

        private const float SwitchMargin = 0.08f;

        private AbstractAgentCastingBehavior DetermineBehavior(List<IAgentBehavior> available, AbstractAgentCastingBehavior current)
        {

            var ranked = DecisionManager.RankCastingBehaviors(available);
            var best = ranked.Count > 0 ? ranked[0] : null;

            if (best == null)
            {

                SotorAimDiagnostics.LogBehaviorRanking(Agent, available, null);
                return current;
            }

            BehaviorOption option = null;
            foreach (var candidate in ranked)
            {
                if (candidate?.Behavior is AbstractAgentCastingBehavior cast
                    && candidate.Target != null && candidate.Target.UtilityValue > 0f
                    && cast.CanDeliverTo(candidate.Target))
                {
                    option = candidate;
                    break;
                }
            }

            if (option == null)
            {
                option = best;
            }

            if (current != null && option.Behavior != current)
            {
                BehaviorOption currentOption = null;
                foreach (var candidate in ranked)
                {
                    if (candidate?.Behavior == current)
                    {
                        currentOption = candidate;
                        break;
                    }
                }

                bool currentStillDeliverable = currentOption != null && currentOption.Target.UtilityValue > 0f
                                               && current.CanDeliverTo(current.CurrentTarget);
                if (currentStillDeliverable
                    && option.Target.UtilityValue < currentOption.Target.UtilityValue + SwitchMargin)
                {

                    SotorAimDiagnostics.LogBehaviorRanking(Agent, available, currentOption);
                    return current;
                }
            }

            SotorAimDiagnostics.LogBehaviorRanking(Agent, available, option);

            if (option.Behavior != current)
            {
                current?.Terminate();
                current?.TacticalBehavior?.Terminate();
            }
            if (option.Behavior is AbstractAgentCastingBehavior chosen)
            {
                chosen.CurrentTarget = option.Target;
                return chosen;
            }
            return null;
        }
    }
}
