using System;
using SOTOR.AbilitySystem.AI;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorDuelWizardAIComponent : WizardAIComponent
    {
        private bool _reported;

        private static float _restAfterCast, _firstMin, _firstMax;
        private static Mission _paceMission;
        private float _restUntil = -1f;
        private int _onCooldown = -1;

        public static void Pace(float restAfterCast, float firstMin, float firstMax)
        {
            _restAfterCast = restAfterCast;
            _firstMin = firstMin;
            _firstMax = firstMax;
            _paceMission = Mission.Current;
        }

        public static void StopPacing()
        {
            _paceMission = null;
            _lichWay.Clear();
        }

        private static readonly System.Collections.Generic.Dictionary<int, float> _lichWay = new System.Collections.Generic.Dictionary<int, float>();
        private static readonly System.Reflection.FieldInfo DecisionTimer =
            HarmonyLib.AccessTools.Field(typeof(WizardAIComponent), "_dtSinceLastOccasional");
        private const float BrainEvalInterval = 3f, GuardEvery = 1f;
        private float _nextGuard, _sinceDecision;

        public static void FightLikeTheLich(Agent agent, float decideEvery)
        {
            if (agent != null) _lichWay[agent.Index] = decideEvery;
        }

        public SotorDuelWizardAIComponent(Agent agent)
            : base(agent)
        {
        }

        private bool LichWay(float dt)
        {
            Mission mission = Mission.Current;
            if (mission == null || mission != _paceMission || !_lichWay.TryGetValue(Agent.Index, out float decideEvery)) return false;
            if (mission.CurrentTime >= _nextGuard)
            {
                _nextGuard = mission.CurrentTime + GuardEvery;
                SotorBossDuelTactics.Guard(Agent);
            }
            _sinceDecision += dt;
            if (_sinceDecision >= decideEvery)
            {
                _sinceDecision = 0f;
                DecisionTimer?.SetValue(this, BrainEvalInterval);
            }
            base.OnTick(dt);
            return true;
        }

        private bool Resting()
        {
            Mission mission = Mission.Current;
            if (mission == null || mission != _paceMission || _restAfterCast <= 0f) return false;
            float now = mission.CurrentTime;
            var abilities = Agent.GetComponent<AbilityComponent>()?.KnownAbilitySystem;
            int cooling = 0;
            if (abilities != null)
                foreach (Ability a in abilities)
                    if (a != null && a.IsOnCooldown()) cooling++;
            if (_onCooldown < 0)
            {
                _onCooldown = cooling;
                _restUntil = now + MBRandom.RandomFloatRanged(_firstMin, _firstMax);
            }
            else if (cooling > _onCooldown) _restUntil = now + _restAfterCast;
            _onCooldown = cooling;
            return now < _restUntil;
        }

        public override void OnTick(float dt)
        {
            try
            {
                if (LichWay(dt)) return;
                if (Resting()) return;
                base.OnTick(dt);
            }
            catch (Exception ex)
            {
                if (!_reported)
                {
                    _reported = true;
                    SotorLog.Error("DuelWizardAI: the apprentice's casting tick threw and was swallowed to keep "
                                   + "the duel alive. He may stop casting from here. If this is inside the shared "
                                   + "casting AI it is a real bug there, not a duel quirk:\n"
                                   + $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }
    }
}
