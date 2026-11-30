using TaleWorlds.Engine;
using TaleWorlds.Library;

namespace SOTOR.AbilitySystem.SFX
{

    public class SotorLightDampener : ScriptComponentBehavior
    {
        public float Duration = 9f;
        public float FadeInDuration = 3f;
        public float FadeOutDuration = 2f;

        public float FadeInIntenisityChange = 500f;
        public float FadeOutIntensityChange = 1200f;
        public float BeginIntensity = 0f;
        public float MaximumIntensity = 2000f;

        private bool _init;
        private float _timer;
        private float _currentIntensity;
        private float _fadeOutBegin;
        private Light _light;

        protected override void OnInit()
        {
            base.OnInit();
            Init();
        }

        protected override void OnEditorInit()
        {
            base.OnEditorInit();
            Init();
        }

        private void Init()
        {
            _fadeOutBegin = Duration - FadeOutDuration;
            var entity = GameEntity;
            if (!entity.IsValid)
            {
                return;
            }
            _light = entity.GetLight();
            if (_light == null)
            {
                return;
            }
            _currentIntensity = BeginIntensity;
            _light.Intensity = BeginIntensity;
            _init = true;
            SetScriptComponentToTick(GetTickRequirement());
        }

        public override TickRequirement GetTickRequirement()
        {
            return TickRequirement.Tick | base.GetTickRequirement();
        }

        protected override void OnTick(float dt)
        {
            base.OnTick(dt);
            Step(dt);
        }

        protected override void OnEditorTick(float dt)
        {
            base.OnEditorTick(dt);
            Step(dt);
        }

        private void Step(float dt)
        {
            if (!_init || _light == null)
            {
                return;
            }
            _timer += dt;
            if (_timer <= FadeInDuration)
            {
                _currentIntensity += FadeInIntenisityChange * dt;
            }
            if (_timer >= _fadeOutBegin)
            {
                _currentIntensity -= FadeOutIntensityChange * dt;
            }
            if (_timer >= Duration)
            {
                _timer = 0f;
                _currentIntensity = BeginIntensity;
            }
            _currentIntensity = MathF.Clamp(_currentIntensity, 0f, MaximumIntensity);
            _light.Intensity = _currentIntensity;
        }
    }
}
