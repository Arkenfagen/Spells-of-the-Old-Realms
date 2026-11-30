using System;
using SandBox;
using SandBox.Missions.AgentBehaviors;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorPanicBehavior : AgentBehavior
    {
        public Func<Vec3, float, Agent> Killer;
        public Vec3[] WanderPoints;

        public Func<Vec3, Vec3> Clamp;

        public Func<Vec3> RunTo;

        private void RunToSpot()
        {
            Vec3 p = RunTo();
            if (Clamp != null) p = Clamp(p);
            GoTo(p, false);
            _nextPick = Mission.CurrentTime + Repick;
        }
        public float Reach = 14f, RunFar = 18f;
        public bool Panicked { get; private set; }

        private const float Repick = 3.5f, CalmAfter = 6f, WalkSpeed = 1.05f, PauseMin = 2f, PauseMax = 6f;
        private bool _forever;
        private float _lastDanger = -99f, _nextPick = -1f, _waitUntil = -1f;
        private Vec3 _target;
        private bool _moving;

        public SotorPanicBehavior(AgentBehaviorGroup behaviorGroup) : base(behaviorGroup)
        {
        }

        public void Panic()
        {
            _forever = true;
            Reach = 60f;
        }

        protected override void OnActivate()
        {
            _moving = false;
            _waitUntil = -1f;
        }

        protected override void OnDeactivate()
        {
            try { Navigator.ClearTarget(); } catch { }
            OwnerAgent.SetMaximumSpeedLimit(-1f, false);
        }

        public override void Tick(float dt, bool isSimulation)
        {
            if (OwnerAgent == null || !OwnerAgent.IsActive()) return;
            float now = Mission.CurrentTime;
            if (_screamAt >= 0f && now >= _screamAt) TryScream(now);

            if (_forever && !Panicked) Scare();
            Agent k = null;
            try { k = Killer?.Invoke(OwnerAgent.Position, Reach); } catch { }
            if (k != null)
            {
                _lastDanger = now;
                if (!Panicked) Scare();
                bool caught = k.Position.DistanceSquared(OwnerAgent.Position) < 9f;
                bool reached = _moving && OwnerAgent.Position.AsVec2.DistanceSquared(_target.AsVec2) < 2.25f;
                if (!_moving || reached || caught || now >= _nextPick) RunFrom(k.Position);
                return;
            }
            if (Panicked)
            {
                if (_forever || now - _lastDanger < CalmAfter)
                {

                    if (!_moving || OwnerAgent.Position.AsVec2.DistanceSquared(_target.AsVec2) < 2.25f || now >= _nextPick)
                    {
                        if (RunTo != null) RunToSpot();
                        else RunFrom(OwnerAgent.Position - OwnerAgent.LookDirection);
                    }
                    return;
                }
                Panicked = false;
                OwnerAgent.SetMaximumSpeedLimit(WalkSpeed, false);
                _moving = false;
            }
            Wander(now);
        }

        private void Scare()
        {
            Panicked = true;
            Startle(OwnerAgent, ActionIndexCache.act_scared_reaction_1, MBRandom.RandomFloat * 0.3f);
            if (!_screamed && _screamAt < 0f)
            {
                _screamAt = Mission.CurrentTime + MBRandom.RandomFloat * ScreamStagger;
                _screamGiveUp = _screamAt + ScreamPatience;
            }
            OwnerAgent.SetMaximumSpeedLimit(-1f, false);
        }

        internal static void Startle(Agent a, ActionIndexCache reaction, float progress)
        {
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            try { if (a.WalkMode) a.EventControlFlags |= Agent.EventControlFlag.Run; } catch { }
            try { a.SetActionChannel(1, reaction, false, 0UL, 0f, 1f, -0.2f, 0.4f, progress, false, -0.2f, 0, true); } catch { }
        }

        internal const float ScreamStagger = 1.2f, ScreamPatience = 4f;
        private const int ScreamsPerSecond = 5;
        private bool _screamed;
        private float _screamAt = -1f, _screamGiveUp;
        private static readonly int[] MaleCries = { -2, -2, -2, -2, -2 }, FemaleCries = { -2, -2, -2, -2, -2 };
        private static int _lastMale = -1, _lastFemale = -1, _inWindow;
        private static float _windowStart = -1f;

        private void TryScream(float now)
        {
            if (!Scream(OwnerAgent, now))
            {
                _screamAt = now > _screamGiveUp ? -1f : now + 0.3f + MBRandom.RandomFloat * 0.7f;
                return;
            }
            _screamAt = -1f;
            _screamed = true;
        }

        internal static bool Scream(Agent a, float now)
        {
            if (now < _windowStart || now - _windowStart >= 1f) { _windowStart = now; _inWindow = 0; }
            if (_inWindow >= ScreamsPerSecond) return false;
            _inWindow++;
            try
            {
                bool female = a.IsFemale;
                int id = Cry(female);
                if (id >= 0) MBSoundEvent.PlaySound(id, a.Position);
                else a.MakeVoice(SkinVoiceManager.VoiceType.Fear, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
            }
            catch { }
            return true;
        }

        private static int Cry(bool female)
        {
            int[] ids = female ? FemaleCries : MaleCries;
            int last = female ? _lastFemale : _lastMale;
            int pick = last >= 0 ? (last + 1 + MBRandom.RandomInt(ids.Length - 1)) % ids.Length : MBRandom.RandomInt(ids.Length);
            if (female) _lastFemale = pick; else _lastMale = pick;
            if (ids[pick] == -2)
            {
                try { ids[pick] = SoundEvent.GetEventIdFromString((female ? "coc/flee_female_" : "coc/flee_male_") + (pick + 1)); }
                catch { ids[pick] = -1; }
            }
            return ids[pick];
        }

        private void RunFrom(Vec3 danger)
        {
            Vec2 away = OwnerAgent.Position.AsVec2 - danger.AsVec2;
            away = away.LengthSquared > 0.01f ? away.Normalized() : new Vec2(MBRandom.RandomFloat - 0.5f, MBRandom.RandomFloat - 0.5f).Normalized();
            float spread = (MBRandom.RandomFloat - 0.5f) * 1.2f;
            foreach (float t in new[] { spread, spread + 0.7f, spread - 0.7f, spread + 1.4f, spread - 1.4f, 2.4f, -2.4f })
            {
                Vec2 d = away;
                d.RotateCCW(t);
                Vec3 probe = OwnerAgent.Position + new Vec3(d.x * RunFar, d.y * RunFar, 1f);
                if (Clamp != null) probe = Clamp(probe);
                Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, probe, false).GetGroundVec3();
                if (!g.IsValid || Math.Abs(g.z - OwnerAgent.Position.z) > 4f) continue;
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref r, g, true);
                if (!r.IsValid()) continue;
                GoTo(g, false);
                _nextPick = Mission.CurrentTime + Repick;
                return;
            }
            _nextPick = Mission.CurrentTime + 1f;
        }

        private void Wander(float now)
        {
            if (WanderPoints == null || WanderPoints.Length == 0) return;
            if (_waitUntil > 0f)
            {
                if (now < _waitUntil) return;
                _waitUntil = -1f;
                OwnerAgent.SetMaximumSpeedLimit(WalkSpeed, false);
                GoTo(WanderPoints[MBRandom.RandomInt(WanderPoints.Length)], true);
                return;
            }
            if (!_moving)
            {
                OwnerAgent.SetMaximumSpeedLimit(WalkSpeed, false);
                GoTo(WanderPoints[MBRandom.RandomInt(WanderPoints.Length)], true);
                return;
            }
            if (OwnerAgent.Position.AsVec2.DistanceSquared(_target.AsVec2) < 1.5f) _waitUntil = now + MBRandom.RandomFloatRanged(PauseMin, PauseMax);
        }

        private void GoTo(Vec3 p, bool walk)
        {
            _target = p;
            _moving = true;
            Vec2 d = p.AsVec2 - OwnerAgent.Position.AsVec2;
            float rot = new Vec3(d.x, d.y, 0f).RotationX;

            try
            {
                Navigator.SetTargetFrame(new WorldPosition(Mission.Scene, UIntPtr.Zero, p, false), rot, 1f, -10f,
                    walk ? Agent.AIScriptedFrameFlags.DoNotRun | Agent.AIScriptedFrameFlags.NoAttack
                         : Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.NeverSlowDown);
            }
            catch { }
        }

        public override float GetAvailability(bool isSimulation) => 1f;

        public override string GetDebugInfo() => "SOTOR panic";

        internal static SotorPanicBehavior On(Agent a)
        {
            if (a == null) return null;
            try
            {
                CampaignAgentComponent c = a.GetComponent<CampaignAgentComponent>();
                if (c == null) return null;
                AgentNavigator nav = c.AgentNavigator ?? c.CreateAgentNavigator();
                DailyBehaviorGroup daily = nav.GetBehaviorGroup<DailyBehaviorGroup>() ?? nav.AddBehaviorGroup<DailyBehaviorGroup>();
                return daily.GetBehavior<SotorPanicBehavior>() ?? daily.AddBehavior<SotorPanicBehavior>();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Panic: {a.Name} got no navigator ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }
    }
}
