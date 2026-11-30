using System;
using SOTOR.AbilitySystem.SFX;
using SOTOR.AbilitySystem.StatusEffects;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public class SotorMistFormScript : AbilityScript
    {
        private const float InterruptArmTime = 0.3f;
        private const string FlightPrefab = "sotor_flyable_object";

        private static SotorMistFormScript _active;
        private static readonly InputKey[] SavedAxisKeys = new InputKey[4];
        private static bool _keysUnbound;
        private static float _savedCameraAddedDistance;
        private static bool _cameraRaised;

        private float _duration = -1f;
        private float _life;
        private bool _entered;
        private bool _exited;
        private Agent _caster;
        private Agent.MortalityState _previousMortality;
        private bool _mortalitySet;
        private GameEntity _flightEntity;
        private SotorFlyableObjectScript _flight;
        private GameKey _attackKey;
        private GameKey _defendKey;
        private float _speedFactor = 1f;

        private Vec3 _takeoff;

        private const float BlindEvery = 0.25f, BlindSearch = 40f;
        private bool _attackFlagCleared;
        private readonly System.Collections.Generic.List<Agent> _blinded = new System.Collections.Generic.List<Agent>();
        private float _blindIn;
        private static readonly MBList<Agent> _near = new MBList<Agent>();

        public static bool IsInMist(Agent agent)
        {
            var active = _active;
            if (agent == null || active == null || active._exited) return false;
            return active._caster == agent || active.CasterAgent == agent;
        }

        public static void RestoreAfterMission()
        {
            if (_keysUnbound || _cameraRaised)
            {
                SotorLog.Info("Mist Form: the mission closed with the mist up; movement keys and camera restored.");
            }
            RestoreKeys();
            RestoreCamera();
            _active = null;
        }

        public override void Initialize(Ability ability, ref GameEntity entity)
        {
            base.Initialize(ability, ref entity);
            _active = this;
        }

        protected override float LifeDuration
        {
            get
            {
                if (_duration < 0f && (CasterAgent != null || _caster != null))
                {
                    _duration = SotorMythicPowers.MistDurationFor(_caster ?? CasterAgent);
                }
                return _duration > 0f ? _duration : base.LifeDuration;
            }
        }

        protected override bool ShouldMove() => true;

        protected override MatrixFrame GetNextGlobalFrame(MatrixFrame oldFrame, float dt)
        {
            var caster = _caster ?? CasterAgent;
            if (caster == null || !caster.IsActive())
            {
                return oldFrame;
            }
            return new MatrixFrame(caster.LookRotation, caster.GetChestGlobalPosition());
        }

        protected override void OnBeforeTick(float dt)
        {
            if (IsFading)
            {
                Exit("ended");
                return;
            }

            var caster = CasterAgent;
            _life += dt;
            if (caster == null || caster.State != AgentState.Active || caster.Health <= 0f)
            {
                if (_flight != null && _flight.IsReady())
                {
                    _flight.DeactivateFlying();
                }
                Exit("caster down");
                Stop();
                return;
            }

            if (!_entered)
            {
                Enter(caster);
                return;
            }

            if (_life > InterruptArmTime && WantsToLand())
            {
                Exit("landed early");
                Stop();
                return;
            }

            _blindIn -= dt;
            if (_blindIn <= 0f)
            {
                _blindIn = BlindEvery;
                BlindAttackers(caster);
            }

            if (_keysUnbound && SavedAxisKeys[0] != InputKey.Invalid && Input.IsKeyDown(SavedAxisKeys[0]))
            {

                float minGround = _indoors ? IndoorMinGround : SotorMythicPowers.MistMinGroundDistance;
                bool ready = _flight != null && _flight.IsReady();
                if (_indoors)
                {
                    if (ready && GetDistanceToGround() > minGround) Fly(dt);
                    else Fly(-dt * 0.5f);
                }
                else if (ready)
                {

                    Vec3 before = _flightEntity.GetGlobalFrame().origin;
                    if (GetDistanceToGround() <= minGround || Blocked(before, NextStep(dt))) Climb(dt);
                    else Fly(dt);
                    Vec3 after = _flightEntity.GetGlobalFrame().origin;
                    _stuckFor = after.DistanceSquared(before) < 0.0004f ? _stuckFor + dt : 0f;
                    if (_stuckFor > StuckAfter)
                    {
                        _stuckFor = 0f;
                        Unstick();
                    }
                }
            }
            else
            {
                _stuckFor = 0f;
            }
        }

        private const float ClimbSpeed = 6f, ClimbCeiling = 40f, StuckAfter = 0.5f, UnstickLift = 1.5f;
        private float _stuckFor;
        private bool _climbLogged;

        private Vec3 NextStep(float dt)
        {
            MatrixFrame frame = _flightEntity.GetGlobalFrame();
            MatrixFrame cam = Mission.Current.GetCameraFrame();
            return frame.origin + cam.rotation.u * (-SotorMythicPowers.MistFlightSpeed * _speedFactor * dt);
        }

        private bool Climb(float dt) => Lift(ClimbSpeed * dt);

        private bool Lift(float by)
        {
            if (_flight == null || _flightEntity == null) return false;
            MatrixFrame frame = _flightEntity.GetGlobalFrame();
            Vec3 from = frame.origin;
            if (from.z - _takeoff.z > ClimbCeiling) return false;
            Vec3 to = from + new Vec3(0f, 0f, by);

            if (Ray(from + new Vec3(0f, 0f, 1.6f), to + new Vec3(0f, 0f, 2.2f)) >= 0f) return false;
            frame.rotation = Mission.Current.GetCameraFrame().rotation;
            frame.origin = to;
            _flight.Advance(frame);
            GameEntity.SetGlobalFrame(frame, true);
            if (!_climbLogged)
            {
                _climbLogged = true;
                SotorLog.Info("Mist Form: rising over something in the way (outdoors).");
            }
            return true;
        }

        private void Unstick()
        {
            if (Lift(UnstickLift)) return;
            Fly(-0.25f);
            SotorLog.Info("Mist Form: no room to rise; backed out of the snag.");
        }

        private void Enter(Agent caster)
        {
            _entered = true;
            _caster = caster;
            try { _speedFactor = SotorVampireUpgrades.Feral(SOTOR.Extensions.AgentExtensions.GetHero(caster)) ? SotorVampireUpgrades.FeralSpeed : 1f; } catch { _speedFactor = 1f; }

            if (caster != null && caster == Agent.Main)
            {
                try { SotorMythicHooks.SetBloodFlag("bp_mist_used"); } catch { }
            }
            try
            {
                caster.AgentVisuals?.SetVisible(false);
                _previousMortality = caster.CurrentMortalityState;
                caster.SetMortalityState(Agent.MortalityState.Invulnerable);
                _mortalitySet = true;

                AgentFlag flags = caster.GetAgentFlags();
                if ((flags & AgentFlag.CanAttack) != 0)
                {
                    caster.SetAgentFlags(flags & ~AgentFlag.CanAttack);
                    _attackFlagCleared = true;
                }

                if (caster.IsPlayerControlled)
                {
                    UnbindKeys();
                    var combat = HotKeyManager.GetCategory("CombatHotKeyCategory");
                    _attackKey = combat?.GetGameKey((int)GameKeyDefinition.Attack);
                    _defendKey = combat?.GetGameKey((int)GameKeyDefinition.Defend);
                }
                RaiseCamera();

                MatrixFrame frame = caster.Frame;
                _takeoff = frame.origin;

                Vec3 chest = frame.origin + new Vec3(0f, 0f, 1.5f);
                float ceiling = Ray(chest, chest + new Vec3(0f, 0f, 8f));
                _indoors = ceiling >= 0f;
                float lift = SotorMythicPowers.MistLiftOnEnter;
                if (_indoors) lift = Math.Max(0f, Math.Min(lift, ceiling - CeilingClearance));
                frame.origin = frame.origin + new Vec3(0f, 0f, lift);
                caster.TeleportToPosition(frame.origin);
                var ge = GameEntity;
                ge.SetGlobalFrame(frame, true);
                InstantiateFlight(frame, caster);

                SotorLog.Info($"Mist Form: {caster.Name} takes the mist for {LifeDuration:0.#}s.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: entering failed ({ex.GetType().Name}: {ex.Message}); ending it.");
                Exit("enter failed");
                Stop();
            }
        }

        private void InstantiateFlight(MatrixFrame frame, Agent caster)
        {
            _flightEntity = TaleWorlds.Engine.GameEntity.Instantiate(Mission.Current.Scene, FlightPrefab, frame, true);
            if (_flightEntity == null)
            {
                SotorLog.Warn($"Mist Form: prefab '{FlightPrefab}' did not instantiate; the caster hovers in place.");
                return;
            }

            _flightEntity.BodyFlag = (BodyFlags)1024;
            _flightEntity.BodyFlag = _flightEntity.BodyFlag | (BodyFlags)0x40000;
            _flightEntity.BodyFlag = _flightEntity.BodyFlag | (BodyFlags)0x2051B189;
            _flightEntity.EntityVisibilityFlags = _flightEntity.EntityVisibilityFlags | (EntityVisibilityFlags)8;
            _flight = _flightEntity.GetFirstScriptOfType<SotorFlyableObjectScript>();
            _flight?.ActivateFlying(caster);
        }

        private float GetDistanceToGround()
        {
            float result = 3f;
            try
            {
                var ge = GameEntity;
                MatrixFrame frame = ge.GetGlobalFrame();
                Vec3 from = frame.origin;
                Vec3 to = frame.origin - frame.rotation.u * 2f;
                using (new TWSharedMutexReadLock(Scene.PhysicsAndRayCastLock))
                {
                    if (Mission.Current.Scene.RayCastForClosestEntityOrTerrain(
                            from, to, out float d, out Vec3 _, out WeakGameEntity _, 0.01f, (BodyFlags)79617))
                    {
                        result = d;
                    }
                }
            }
            catch
            {

            }
            return result;
        }

        private void Fly(float dt)
        {
            if (_flight == null || _flightEntity == null)
            {
                return;
            }
            MatrixFrame frame = _flightEntity.GetGlobalFrame();
            Vec3 from = frame.origin;
            frame.rotation = Mission.Current.GetCameraFrame().rotation;

            frame.origin = frame.origin + frame.rotation.u * (-SotorMythicPowers.MistFlightSpeed * _speedFactor * dt);

            if (Blocked(from, frame.origin))
            {
                frame.origin = from;
                if (!_blockLogged)
                {
                    _blockLogged = true;
                    SotorLog.Info("Mist Form: the flight stopped at a wall or ceiling (no flying through them).");
                }
            }
            _flight.Advance(frame);
            var ge = GameEntity;
            ge.SetGlobalFrame(frame, true);
        }

        private const float CeilingClearance = 2.0f;
        private const float IndoorMinGround = 0.4f;
        private const float BlockMargin = 0.6f;
        private bool _indoors, _blockLogged;

        private const BodyFlags RayExcludes = (BodyFlags)(79617 & ~0x200);

        private static float Ray(Vec3 from, Vec3 to)
        {
            try
            {
                using (new TWSharedMutexReadLock(Scene.PhysicsAndRayCastLock))
                {
                    if (Mission.Current.Scene.RayCastForClosestEntityOrTerrain(from, to, out float d, out Vec3 _, out WeakGameEntity _, 0.01f, RayExcludes))
                        return d;
                }
            }
            catch
            {

            }
            return -1f;
        }

        private static bool Blocked(Vec3 from, Vec3 to)
        {
            Vec3 step = to - from;
            float len = step.Length;
            if (len < 0.0001f) return false;
            Vec3 ahead = to + step * (BlockMargin / len);
            foreach (float z in new[] { 0.8f, 1.6f })
            {
                Vec3 up = new Vec3(0f, 0f, z);
                if (Ray(from + up, ahead + up) >= 0f) return true;
            }
            return false;
        }

        private void BlindAttackers(Agent caster)
        {
            try
            {
                Mission mission = Mission.Current;
                if (mission == null || caster.Team == null) return;
                foreach (Agent a in mission.Agents)
                {
                    if (a == null || a == caster || !a.IsActive() || !a.IsAIControlled || a.Team == null || !a.Team.IsEnemyOf(caster.Team)) continue;
                    Agent target = a.GetTargetAgent();
                    bool mine = _blinded.Contains(a);
                    bool onHim = target == caster || (target != null && target == caster.MountAgent);
                    if (!onHim && !(mine && (target == null || !target.IsActive()))) continue;
                    if (!mine)
                    {
                        a.SetAutomaticTargetSelection(false);
                        _blinded.Add(a);
                    }
                    Agent other = NearestOtherFoe(a, caster);
                    if (other != null) a.SetTargetAgent(other);
                    else a.InvalidateTargetAgent();
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: turning his attackers away failed harmlessly ({ex.GetType().Name}: {ex.Message}).");
            }
        }

        private static Agent NearestOtherFoe(Agent seeker, Agent caster)
        {
            _near.Clear();
            var found = Mission.Current.GetNearbyEnemyAgents(seeker.Position.AsVec2, BlindSearch, seeker.Team, _near);
            if (found == null) return null;
            Agent best = null;
            float bestD = float.MaxValue;
            foreach (Agent e in found)
            {
                if (e == null || e == caster || e == caster.MountAgent || !e.IsActive()) continue;
                float d = e.Position.DistanceSquared(seeker.Position);
                if (d < bestD)
                {
                    bestD = d;
                    best = e;
                }
            }
            return best;
        }

        private bool WantsToLand()
        {
            var caster = _caster;
            if (caster == null || !caster.IsPlayerControlled)
            {
                return false;
            }
            var logic = Mission.Current?.GetMissionBehavior<AbilityManagerMissionLogic>();
            if (logic != null && logic.CurrentState != AbilityModeState.Off)
            {
                return false;
            }
            return AbilityManagerMissionLogic.IsGameKeyPressed(_attackKey, InputKey.LeftMouseButton)
                || AbilityManagerMissionLogic.IsGameKeyPressed(_defendKey, InputKey.RightMouseButton);
        }

        protected override void OnRemoved(int removeReason)
        {
            Exit("removed");
            base.OnRemoved(removeReason);
        }

        private void Exit(string why)
        {
            if (_exited)
            {
                return;
            }
            _exited = true;
            if (_active == this)
            {
                _active = null;
            }

            RestoreKeys();
            RestoreCamera();

            var caster = _caster;
            if (!_entered || caster == null)
            {
                return;
            }

            try
            {
                if (caster.State == AgentState.Unconscious || caster.State == AgentState.Killed)
                {
                    caster.AgentVisuals?.GetEntity()?.ActivateRagdoll();
                }
                caster.AgentVisuals?.SetVisible(true);
                if (_mortalitySet)
                {
                    caster.SetMortalityState(_previousMortality);
                    _mortalitySet = false;
                }
                if (_attackFlagCleared && caster.IsActive())
                {
                    caster.SetAgentFlags(caster.GetAgentFlags() | AgentFlag.CanAttack);
                    _attackFlagCleared = false;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: restoring the caster failed ({ex.GetType().Name}: {ex.Message}).");
            }

            int lost = _blinded.Count;
            foreach (Agent a in _blinded)
            {
                try { if (a != null && a.IsActive()) a.SetAutomaticTargetSelection(true); } catch { }
            }
            _blinded.Clear();
            if (lost > 0) SotorLog.Info($"Mist Form: {lost} enemy(ies) lost sight of {caster.Name} in the mist.");

            try
            {
                _flight?.DeactivateFlying();
                _flightEntity?.Remove(0);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: removing the flight seat failed ({ex.GetType().Name}: {ex.Message}).");
            }
            _flight = null;
            _flightEntity = null;

            try
            {
                var effects = caster.IsActive() ? caster.GetComponent<StatusEffectComponent>() : null;
                if (effects != null)
                {
                    foreach (var id in SotorMythicPowers.MistStatusIds)
                    {
                        effects.ExpireStatusEffect(id);
                    }
                }

                SotorVampireUpgrades.OnMistLanded(caster);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: ending the mist effects failed ({ex.GetType().Name}: {ex.Message}).");
            }

            SotorLog.Info($"Mist Form: {caster.Name} takes shape again ({why}, after {_life:0.#}s).");
            if (caster.IsMainAgent) GroundAfterMist(caster, _takeoff, 0);
        }

        private const int GroundCheckFrames = 30, HangingFrames = 15, MostFrames = 600;
        private const float FloatingAbove = 0.8f, Dropping = 0.005f;

        private static void GroundAfterMist(Agent caster, Vec3 takeoff, int frames, float lastZ = float.NaN, int still = 0)
        {
            SotorNextFrame.Run(() =>
            {
                try
                {
                    if (caster == null || !caster.IsActive() || Mission.Current == null || IsInMist(caster)) return;
                    Vec3 at = caster.Position;
                    if (frames < GroundCheckFrames) { GroundAfterMist(caster, takeoff, frames + 1, at.z, 0); return; }

                    bool falling = !float.IsNaN(lastZ) && lastZ - at.z > Dropping;
                    int hang = falling ? 0 : still + 1;
                    Scene scene = Mission.Current.Scene;
                    bool above = scene.RayCastForClosestEntityOrTerrain(at + new Vec3(0f, 0f, 0.3f), at - new Vec3(0f, 0f, 40f), out float d, 0.01f)
                                 && d - 0.3f > FloatingAbove;
                    if ((falling || (above && hang < HangingFrames)) && frames < MostFrames)
                    {
                        GroundAfterMist(caster, takeoff, frames + 1, at.z, hang);
                        return;
                    }
                    if (above)
                    {
                        Vec3 floor = at - new Vec3(0f, 0f, d - 0.3f - 0.05f);
                        caster.TeleportToPosition(floor);
                        SotorLog.Info($"Mist Form: {caster.Name} hung {d - 0.3f:0.0} m above the floor after the mist; put down on it.");
                    }
                    if (caster.GetCurrentNavigationFaceId() < 0 && takeoff != Vec3.Zero)
                    {
                        caster.TeleportToPosition(takeoff);
                        SotorLog.Info($"Mist Form: {caster.Name} took shape off any walkable ground; back where the mist was taken.");
                    }
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Mist Form: grounding after the mist failed ({ex.GetType().Name}): {ex.Message}");
                }
            });
        }

        private static void UnbindKeys()
        {
            if (_keysUnbound)
            {
                return;
            }
            try
            {
                var context = HotKeyManager.GetCategory("Generic");
                for (int i = 0; i < 4; i++)
                {
                    SavedAxisKeys[i] = context.GetGameKey(i).KeyboardKey.InputKey;
                }
                _keysUnbound = true;
                for (int i = 1; i < 4; i++)
                {
                    context.GetGameKey(i).KeyboardKey.ChangeKey(InputKey.Invalid);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: could not unbind the movement keys ({ex.GetType().Name}: {ex.Message}).");
                RestoreKeys();
            }
        }

        private static void RestoreKeys()
        {
            if (!_keysUnbound)
            {
                return;
            }
            try
            {
                var context = HotKeyManager.GetCategory("Generic");
                for (int i = 0; i < 4; i++)
                {
                    context.GetGameKey(i).KeyboardKey.ChangeKey(SavedAxisKeys[i]);
                }
                _keysUnbound = false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mist Form: could not restore the movement keys ({ex.GetType().Name}: {ex.Message}).");
            }
        }

        private static void RaiseCamera()
        {
            if (_cameraRaised)
            {
                return;
            }
            _savedCameraAddedDistance = Mission.CameraAddedDistance;
            Mission.CameraAddedDistance = SotorMythicPowers.MistCameraAddedDistance;
            _cameraRaised = true;
        }

        private static void RestoreCamera()
        {
            if (!_cameraRaised)
            {
                return;
            }
            Mission.CameraAddedDistance = _savedCameraAddedDistance;
            _cameraRaised = false;
        }
    }
}
