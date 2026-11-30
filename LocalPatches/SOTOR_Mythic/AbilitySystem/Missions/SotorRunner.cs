using System;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorRunner
    {
        public enum Mode { Steered, Ai, Carried }

        private const float RunPace = 3.8f, RunSpeed = 5.6f, Window = 1f;
        private const Agent.AIScriptedFrameFlags RunFlags = Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.NeverSlowDown;

        private readonly Agent _agent;
        private readonly string _who;
        private Vec3 _to, _last;
        private bool _going, _controllerChanged, _steeredWorks;
        private float _window, _moved;
        private int _slowWindows, _logged;

        public Mode Current { get; private set; } = Mode.Steered;
        public float LastPace { get; private set; }

        public SotorRunner(Agent agent, string who)
        {
            _agent = agent;
            _who = who;
        }

        public bool Valid => _agent != null && _agent.IsActive();

        public void Go(Vec3 to)
        {
            if (!Valid) return;
            _to = to;
            if (!_going)
            {
                _going = true;
                _last = _agent.Position;
                _window = _moved = 0f;
                _slowWindows = 0;
                SotorLog.Info($"Runner: {_who} runs ({Current}).");
            }
            else if (Current != Mode.Steered && _steeredWorks)
            {
                SotorLog.Info($"Runner: {_who}, a new leg: steered again (it ran her before).");
                Current = Mode.Steered;
                _slowWindows = 0;
            }
            Apply();
        }

        public void Tick(float dt)
        {
            if (!_going || !Valid) return;
            Vec3 at = _agent.Position;
            float step = at.Distance(_last);
            if (step < 3f) _moved += step;
            _last = at;
            _window += dt;
            if (_window >= Window)
            {
                LastPace = _moved / _window;
                Judge(LastPace);
                _window = _moved = 0f;
            }
            switch (Current)
            {
                case Mode.Steered: Steer(); break;
                case Mode.Ai: KeepAi(); break;
                case Mode.Carried: KeepAi(); Carry(dt); break;
            }
        }

        public void Stop()
        {
            if (!_going) return;
            _going = false;
            if (!Valid) return;
            Release();
            try { _agent.DisableScriptedMovement(); } catch { }
            SotorLog.Info($"Runner: {_who} stops ({Current}, last pace {LastPace:0.0} m/s).");
        }

        private void Judge(float pace)
        {
            if (pace >= RunPace)
            {
                _slowWindows = 0;
                if (Current == Mode.Steered && !_steeredWorks)
                {
                    _steeredWorks = true;
                    SotorLog.Info($"Runner: {_who} runs steered at {pace:0.0} m/s.");
                }
                return;
            }

            if (_logged < 6)
            {
                _logged++;
                SotorLog.Info($"Runner: {_who} slow at {pace:0.0} m/s ({Current}, walk mode {(_agent.WalkMode ? "on" : "off")}).");
            }
            if (Current == Mode.Carried || ++_slowWindows < 2) return;
            _slowWindows = 0;
            Mode was = Current;
            Current = Current == Mode.Steered ? Mode.Ai : Mode.Carried;
            SotorLog.Warn($"Runner: {_who} at {pace:0.0} m/s ({was}, walk mode {(_agent.WalkMode ? "on" : "off")}); now {Current}.");
            Apply();
        }

        private void Apply()
        {
            if (Current == Mode.Steered)
            {
                if (_agent.Controller != AgentControllerType.None)
                {
                    try { _agent.DisableScriptedMovement(); } catch { }
                    _agent.Controller = AgentControllerType.None;
                    _controllerChanged = true;
                }
                Steer();
                return;
            }
            Release();
            GiveAi();
        }

        private void Release()
        {
            try
            {
                _agent.MovementInputVector = Vec2.Zero;
                _agent.MovementFlags = 0;
            }
            catch { }
            if (!_controllerChanged) return;
            _controllerChanged = false;
            try { _agent.Controller = AgentControllerType.AI; } catch { }
        }

        private void Steer()
        {
            try
            {
                Vec2 d = _to.AsVec2 - _agent.Position.AsVec2;
                if (d.LengthSquared < 0.0001f) return;
                d = d.Normalized();
                _agent.LookDirection = new Vec3(d.x, d.y, 0f);
                _agent.SetMovementDirection(in d);
                _agent.MovementInputVector = new Vec2(0f, 1f);
                _agent.MovementFlags = Agent.MovementControlFlag.Forward;
                Run();
            }
            catch { }
        }

        private void GiveAi()
        {
            try
            {
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, _to, false);
                _agent.SetScriptedPosition(ref pos, false, RunFlags);
                Run();
            }
            catch { }
        }

        private void KeepAi()
        {
            Run();
            try
            {
                if ((_agent.GetScriptedFlags() & Agent.AIScriptedFrameFlags.GoToPosition) == 0) GiveAi();
            }
            catch { }
        }

        private void Run()
        {
            try { _agent.SetMaximumSpeedLimit(-1f, false); } catch { }
            try { if (_agent.WalkMode) _agent.EventControlFlags |= Agent.EventControlFlag.Run; } catch { }
        }

        private void Carry(float dt)
        {
            try
            {
                Vec3 p = _agent.Position;
                Vec2 line = _to.AsVec2 - p.AsVec2;
                float dist = line.Length;
                if (dist < 0.3f) return;
                Vec2 v = _agent.Velocity.AsVec2;
                float own = v.Length;
                float extra = Math.Max(0f, RunSpeed - own) * dt;
                if (extra <= 0.0001f) return;
                Vec2 n = own > 0.8f ? v * (1f / own) : line * (1f / dist);
                extra = Math.Min(extra, dist);
                Vec3 next = new Vec3(p.x + n.x * extra, p.y + n.y * extra, p.z);
                float ground = Mission.Current.Scene.GetGroundHeightAtPosition(next + new Vec3(0f, 0f, 0.6f), (BodyFlags)544321929);
                if (!float.IsNaN(ground) && Math.Abs(ground - p.z) < 1.0f) next.z = ground;
                _agent.TeleportToPosition(next);
            }
            catch { }
        }
    }
}
