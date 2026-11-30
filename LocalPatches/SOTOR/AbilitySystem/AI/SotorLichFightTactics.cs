using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.AI
{

    internal sealed class SotorLichFightTactics
    {
        private const float GuardRecheck = 1f;

        private const float ThoughtEvery = 2f;
        private const float HoldFor = 2.5f;
        private const float ShunFor = 8f;

        private readonly Agent _agent;
        private bool _started;
        private float _nextGuard;
        private float _nextThought;
        private AbstractAgentCastingBehavior _held;
        private float _heldSince;
        private readonly Dictionary<AbstractAgentCastingBehavior, float> _shun = new Dictionary<AbstractAgentCastingBehavior, float>();

        public const float DuelEvalEvery = SotorBossDuelTactics.DuelEvalInterval;
        public const float FieldEvalEvery = 3f;

        private bool? _inMythicFight;

        public float EvalEvery
        {
            get
            {
                if (_inMythicFight == null && Mission.Current != null)
                    _inMythicFight = SotorMythicHooks.IsMythicMission(Mission.Current);
                return _inMythicFight == true ? DuelEvalEvery : FieldEvalEvery;
            }
        }

        public List<IAgentBehavior> Filter(List<IAgentBehavior> available, AbstractAgentCastingBehavior current)
        {
            if (available == null || Mission.Current == null) return available;
            float now = Mission.Current.CurrentTime;
            if (current != null && current == _held && now - _heldSince >= HoldFor && current.IsReadyToCast())
            {
                _shun[current] = now + ShunFor;
                SotorLog.Debug($"LichThinks: {_agent.Name} gives up on {current.AbilityTemplate?.StringID} after "
                              + $"{now - _heldSince:0.0}s uncast; something else for {ShunFor:0}s.");
                _held = null;
            }
            return available.FindAll(b => !(b is AbstractAgentCastingBehavior c && _shun.TryGetValue(c, out float until) && until > now));
        }

        public void NotePick(AbstractAgentCastingBehavior picked)
        {
            if (picked == _held || Mission.Current == null) return;
            _held = picked;
            _heldSince = Mission.Current.CurrentTime;
        }

        public SotorLichFightTactics(Agent agent)
        {
            _agent = agent;
        }

        public static bool IsHim(Agent agent) => agent != null && SotorRogueNecromancer.CastsAsLich(agent.Character)
                                                 && !SotorRogueNecromancer.IsVeiledLich(agent.Character);

        public bool Tick()
        {
            try
            {
                Mission mission = Mission.Current;
                if (mission == null || mission.IsFriendlyMission || !_agent.IsActive()
                    || _agent.Controller != AgentControllerType.AI || _agent.CurrentWatchState != Agent.WatchState.Alarmed) return false;
                if (!_started)
                {
                    _started = true;
                    SotorLog.Debug($"LichFight: {_agent.Name} fights on guard; his spells are the casting brain's.");
                }
                float now = mission.CurrentTime;
                if (now >= _nextGuard)
                {
                    _nextGuard = now + GuardRecheck;
                    SotorBossDuelTactics.Guard(_agent);
                }
                if (SotorLog.MinLevel <= SotorLog.Level.Debug && now >= _nextThought)
                {
                    _nextThought = now + ThoughtEvery;
                    LogThought();
                }
                return true;
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"LichFight failed harmlessly: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        private void LogThought()
        {
            try
            {
                var brain = _agent.GetComponent<WizardAIComponent>();
                var b = brain?.CurrentCastingBehavior;
                string spell = b?.AbilityTemplate?.StringID ?? "(nothing)";
                float score = b?.CurrentTarget?.UtilityValue ?? 0f;
                bool ready = b != null && b.IsReadyToCast();
                bool deliverable = b != null && b.CanDeliverTo(b.CurrentTarget);
                float nearest = -1f;
                foreach (Agent a in Mission.Current.Agents)
                {
                    if (a == null || !a.IsActive() || !a.IsHuman || !a.IsEnemyOf(_agent)) continue;
                    float d = a.Position.Distance(_agent.Position);
                    if (nearest < 0f || d < nearest) nearest = d;
                }
                var hero = SOTOR.Extensions.AgentExtensions.GetHero(_agent);
                string winds = hero != null && SOTOR.Extensions.HeroExtensions.GetExtendedInfo(hero) != null
                    ? $"{SOTOR.Extensions.HeroExtensions.GetWindsOfMagic(hero):0}/{SOTOR.Extensions.HeroExtensions.GetMaxWindsOfMagic(hero):0}"
                    : "?";
                SotorLog.Debug($"LichThinks: {_agent.Name} holds {spell} (score {score:0.00}, ready {ready}, deliverable {deliverable}); "
                              + $"nearest enemy {nearest:0.0} m; Winds {winds}; body {_agent.GetCurrentActionType(0)}/{_agent.GetCurrentActionType(1)}.");
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"LichThinks failed harmlessly: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
