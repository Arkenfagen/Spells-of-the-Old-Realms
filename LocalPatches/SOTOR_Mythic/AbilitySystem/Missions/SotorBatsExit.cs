using System;
using SOTOR.AbilitySystem.StatusEffects;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorBatsExit
    {
        private const string BatsPrefab = "bats_vfx", BatsSound = "sotor_bats_loop", MistFog = "mistwalk_base";
        private const float BatsSpeed = 6f, BatsHeight = 1.2f;

        private readonly Mission _mission;
        private readonly Agent _who;
        private readonly string _where;
        private GameEntity _bats;
        private SoundEvent _sound;
        private MatrixFrame _frame;
        private Vec3 _to;
        private bool _flying;
        private float _until;

        public bool Done { get; private set; }

        public SotorBatsExit(Mission mission, Agent who, string where)
        {
            _mission = mission;
            _who = who;
            _where = where;
        }

        public void Burst()
        {
            if (_who == null || !_who.IsActive() || _bats != null) { Done = true; return; }
            try { _who.SetMaximumSpeedLimit(0f, false); } catch { }
            try { _who.SetMortalityState(Agent.MortalityState.Invulnerable); } catch { }
            try { _who.AgentVisuals?.SetVisible(false); } catch { }
            _frame = new MatrixFrame(_who.LookRotation, _who.GetChestGlobalPosition());
            try { _bats = GameEntity.Instantiate(_mission.Scene, BatsPrefab, _frame); } catch { }
            try { _who.GetComponent<StatusEffectComponent>()?.RunStatusEffect(MistFog, _who, 30f, false); } catch { }
            try
            {
                int id = SoundEvent.GetEventIdFromString(BatsSound);
                if (id >= 0)
                {
                    _sound = SoundEvent.CreateEvent(id, _mission.Scene);
                    _sound?.SetPosition(_who.Position);
                    _sound?.Play();
                }
            }
            catch { }
            SotorLog.Info($"{_where}: {_who.Name} bursts into bats ({(_bats != null ? BatsPrefab : "no " + BatsPrefab)}).");
        }

        public void FlyTo(Vec3 to, float most = 15f)
        {
            if (_bats == null) Burst();
            _to = to + new Vec3(0f, 0f, BatsHeight);
            _flying = true;
            _until = _mission.CurrentTime + most;
            try { if (_who != null && _who.IsActive()) _who.FadeOut(true, true); } catch { }
        }

        public void Tick(float dt)
        {
            if (Done || _bats == null) return;
            if (!_flying)
            {
                if (_who == null || !_who.IsActive()) { End(); return; }
                _frame.origin = _who.GetChestGlobalPosition();
            }
            else
            {
                Vec3 step = _to - _frame.origin;
                float left = step.Length, move = BatsSpeed * dt;
                if (left <= move + 0.05f || _mission.CurrentTime > _until) { End(); return; }
                step.Normalize();
                _frame.origin += step * move;
                try { _frame.rotation = Mat3.CreateMat3WithForward(step); } catch { }
            }
            try { _bats.SetGlobalFrame(_frame); } catch { }
            try { _sound?.SetPosition(_frame.origin); } catch { }
        }

        public void End()
        {
            if (Done) return;
            try { _bats?.Remove(0); } catch { }
            _bats = null;
            try { _sound?.Stop(); _sound?.Release(); } catch { }
            _sound = null;
            try { if (_who != null && _who.IsActive()) _who.FadeOut(true, true); } catch { }
            Done = true;
            SotorLog.Info($"{_where}: the bats are gone.");
        }
    }

    internal sealed class SotorBatsArrive
    {
        private const string BatsPrefab = "bats_vfx", BatsSound = "sotor_bats_loop", MistFog = "mistwalk_base";
        private const float FlySpeed = 7f, BurstFor = 1.2f, MostFor = 4f;

        private readonly Mission _mission;
        private readonly Agent _who;
        private readonly string _where;
        private GameEntity _bats, _burst;
        private SoundEvent _sound;
        private MatrixFrame _frame;
        private float _startedAt, _burstUntil;
        private bool _flying, _shown;

        public bool Done { get; private set; }

        public SotorBatsArrive(Mission mission, Agent who, string where)
        {
            _mission = mission;
            _who = who;
            _where = where;
        }

        public static void Hide(Agent who)
        {
            try { who?.AgentVisuals?.SetVisible(false); } catch { }
        }

        public void Start(Vec3 from)
        {
            if (_who == null || !_who.IsActive()) { Done = true; return; }
            Vec3 to = _who.GetChestGlobalPosition();
            Vec3 dir = to - from;
            if (dir.LengthSquared < 0.01f) dir = Vec3.Forward;
            dir.Normalize();
            _frame = new MatrixFrame(Mat3.CreateMat3WithForward(dir), from);
            try { _bats = GameEntity.Instantiate(_mission.Scene, BatsPrefab, _frame); } catch { }
            try
            {
                int id = SoundEvent.GetEventIdFromString(BatsSound);
                if (id >= 0) { _sound = SoundEvent.CreateEvent(id, _mission.Scene); _sound?.SetPosition(from); _sound?.Play(); }
            }
            catch { }
            _flying = true;
            _startedAt = _mission.CurrentTime;
            SotorLog.Info($"{_where}: {_who.Name} flies in as bats from {from.Distance(to):0.0} m off.");
        }

        public void Tick(float dt)
        {
            if (Done) { TickAfter(); return; }
            float now = _mission.CurrentTime;
            if (_flying)
            {
                Vec3 to = _who != null && _who.IsActive() ? _who.GetChestGlobalPosition() : _frame.origin;
                Vec3 step = to - _frame.origin;
                float left = step.Length, move = FlySpeed * dt;
                if (left <= move + 0.05f || now - _startedAt > MostFor) { Show(); return; }
                step.Normalize();
                _frame.origin += step * move;
                try { _frame.rotation = Mat3.CreateMat3WithForward(step); } catch { }
                try { _bats?.SetGlobalFrame(_frame); } catch { }
                try { _sound?.SetPosition(_frame.origin); } catch { }
                return;
            }
            if (_shown && now >= _burstUntil) Finish();
        }

        private void Show()
        {
            _flying = false;
            try { _bats?.Remove(0); } catch { }
            _bats = null;
            if (_who != null && _who.IsActive())
            {
                try { _who.AgentVisuals?.SetVisible(true); } catch { }
                try { _burst = GameEntity.Instantiate(_mission.Scene, BatsPrefab, new MatrixFrame(_who.LookRotation, _who.GetChestGlobalPosition())); } catch { }
                try { _who.GetComponent<StatusEffectComponent>()?.RunStatusEffect(MistFog, _who, BurstFor + 0.5f, false); } catch { }
            }
            _shown = true;
            _burstUntil = _mission.CurrentTime + BurstFor;

            Done = true;
            SotorLog.Info($"{_where}: {_who?.Name} appears out of the bats.");
        }

        private void Finish()
        {
            _shown = false;
            try { _burst?.Remove(0); } catch { }
            _burst = null;
            try { _sound?.Stop(); _sound?.Release(); } catch { }
            _sound = null;
        }

        public void TickAfter()
        {
            if (_shown && _mission.CurrentTime >= _burstUntil) Finish();
        }

        public void End()
        {
            if (_flying) Show();
            Finish();
            Done = true;
        }
    }
}
