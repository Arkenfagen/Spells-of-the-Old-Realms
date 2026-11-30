using System.Linq;
using SandBox.Objects.Usables;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.SFX
{

    public class SotorFlyableObjectScript : ScriptComponentBehavior
    {
        private StandingPoint _sittingPoint;
        private Chair _chair;
        private Agent _rider;
        private bool _seated;
        private bool _init;
        private bool _sitDownSkipped;
        private bool _standUpSkipped;

        public bool IsReady() => _init && _seated;

        protected override void OnInit()
        {
            base.OnInit();
            SetScriptComponentToTick(GetTickRequirement());
            FindChair();
        }

        public override TickRequirement GetTickRequirement()
        {
            return TickRequirement.Tick | base.GetTickRequirement();
        }

        private void FindChair()
        {
            if (_chair != null) return;
            var ge = GameEntity;
            _chair = ge.GetScriptComponents<Chair>().FirstOrDefault();
            if (_chair?.StandingPoints != null && _chair.StandingPoints.Count > 0)
            {
                _sittingPoint = _chair.StandingPoints[0];
            }
        }

        protected override void OnRemoved(int removeReason)
        {

            if (_seated)
            {
                try { DeactivateFlying(); }
                catch (System.Exception ex) { SotorLog.Warn($"Mist Form: the flight seat's cleanup at removal failed ({ex.GetType().Name})."); }
            }
            base.OnRemoved(removeReason);
        }

        protected override void OnTick(float dt)
        {
            if (!_init || _rider == null)
            {
                return;
            }
            base.OnTick(dt);
            if (!_rider.IsActive())
            {
                return;
            }

            if (_sittingPoint != null && _rider.CurrentlyUsedGameObject == _sittingPoint)
            {
                SetAction(ActionIndexCache.Create("act_sit_1"));
                _seated = true;
            }
            if (!_seated)
            {
                return;
            }

            if (!_standUpSkipped && _rider.GetCurrentAction(0) == ActionIndexCache.Create("act_stand_up_to_front"))
            {
                SetAction(ActionIndexCache.act_none);
                _standUpSkipped = true;
            }
            if (!_sitDownSkipped && _rider.GetCurrentAction(0) == ActionIndexCache.Create("act_sit_down_from_front"))
            {
                SetAction(ActionIndexCache.Create("act_sit_1"));
                _sitDownSkipped = true;
            }

            var ge = GameEntity;
            _rider.TeleportToPosition(ge.GlobalPosition);
        }

        public void Advance(MatrixFrame frame)
        {
            var ge = GameEntity;
            ge.SetGlobalFrame(frame, true);
            var child = ge.GetChild(0);
            child.SetGlobalFrame(frame, true);
        }

        public void ActivateFlying(Agent rider)
        {
            _rider = rider ?? Agent.Main;
            FindChair();
            if (_chair == null || _sittingPoint == null || _rider == null)
            {
                SotorLog.Warn("Mist Form: the flight seat has no chair or sitting point; the caster stays where he is.");
                return;
            }
            _chair.Activate();
            if (!_init)
            {
                _sittingPoint.SetUserForClient(_rider);
                var ge = GameEntity;
                _rider.TeleportToPosition(ge.GlobalPosition + Vec3.Up);
                _rider.UseGameObject(_sittingPoint, -1);
                _init = true;
            }
        }

        public void DeactivateFlying()
        {
            var rider = _rider;

            if (rider != null && rider.Mission != null && rider.IsActive())
            {
                rider.AgentVisuals?.SetVisible(true);
                SetAction(ActionIndexCache.act_none);
                rider.StopUsingGameObject(true, (Agent.StopUsingGameObjectFlags)1);
            }
            _sittingPoint?.SetDisabledAndMakeInvisible(false, false);
            _seated = false;
        }

        private void SetAction(ActionIndexCache action)
        {
            _rider?.SetActionChannel(0, action, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
        }
    }
}
