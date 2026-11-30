using System;
using SOTOR.AbilitySystem.StatusEffects;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorCountessMist : MissionLogic
    {
        private const int MaxUses = 2;

        private const float HideFor = 8f, HideDist = 20f, ReturnBehind = 3.5f, WindsShare = 0.5f;
        private const float HalfAt = 0.5f, DownAt = 1.5f;
        private const float BatsSpeed = 9f, BatsHeight = 1.2f, ReturnBurstFor = 1.4f;
        private const string BatsPrefab = "bats_vfx", BatsSound = "sotor_bats_loop", MistFog = "mistwalk_base";

        private static readonly string[] VanishLines = { "sotor_vp2_cm_vanish_1", "sotor_vp2_cm_vanish_2" };

        internal static SotorCountessMist Current { get; private set; }

        private Agent _her, _seenOf;
        private float _hpSeen;
        private int _uses, _lastVanishLine = -1;
        private bool _away;
        private float _awayAt;
        private Team _team;
        private Formation _formation;
        private Agent.MortalityState _mortality;
        private GameEntity _bats, _burst;
        private SoundEvent _batsSound;
        private MatrixFrame _batsFrame;
        private Vec3 _hide;
        private float _burstUntil, _lookAt;

        public SotorCountessMist()
        {
            Current = this;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            ClearBats();
            ClearBurst();
            if (Current == this) Current = null;
        }

        internal static bool IsCountess(Agent a)
        {
            if (a == null || !a.IsHuman) return false;
            return (a.Character as CharacterObject)?.HeroObject?.StringId == SotorMentorHeroes.CountessId;
        }

        internal static bool Handled(Agent a, float downAt = 1.5f)
        {
            var m = Current;
            if (m == null || m.Mission == null || !ReferenceEquals(m.Mission, Mission.Current) || !IsCountess(a)) return false;
            return m.OnHurt(a);
        }

        internal static bool IsAway(Agent a) => Current != null && Current._away && Current._her == a && a != null;

        internal static void ResetUses()
        {
            var m = Current;
            if (m == null || m.Mission == null || !ReferenceEquals(m.Mission, Mission.Current)) return;
            m._uses = 0;
            m._seenOf = null;
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (IsCountess(affectedAgent)) OnHurt(affectedAgent);
        }

        private bool OnHurt(Agent a)
        {
            try
            {
                if (a == null || !a.IsActive()) return false;

                if (_away && _her == a) { a.Health = a.HealthLimit; return true; }
                if (_uses >= MaxUses || Agent.Main == null) return false;
                float max = a.HealthLimit, hp = a.Health;

                if (hp <= DownAt) { Seen(a, hp); return false; }
                if (hp > max * HalfAt) { Seen(a, hp); return false; }
                Vanish(a, $"{hp:0} of {max:0} hp left");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's mist: a blow's check failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                TickBurst();
                if (_away) { TickAway(dt); return; }

                if (_uses < MaxUses && Agent.Main != null && Mission.Mode == MissionMode.Battle)
                {
                    if ((_her == null || !_her.IsActive()) && Mission.CurrentTime >= _lookAt)
                    {
                        _lookAt = Mission.CurrentTime + 2f;
                        _her = FindHer();
                    }
                    if (_her != null && _her.IsActive())
                    {
                        float hp = _her.Health, half = _her.HealthLimit * HalfAt;
                        bool crossed = _seenOf == _her && _hpSeen > half && hp <= half && hp > DownAt;
                        Seen(_her, hp);
                        if (crossed) OnHurt(_her);
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's mist: a tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Agent FindHer()
        {
            foreach (Agent a in Mission.Agents) if (a != null && a.IsActive() && IsCountess(a)) return a;
            return null;
        }

        private void Seen(Agent a, float hp)
        {
            _seenOf = a;
            _hpSeen = hp;
        }

        private void Vanish(Agent a, string why)
        {
            _her = a;
            _uses++;
            _away = true;
            _awayAt = Mission.CurrentTime;
            _team = a.Team;
            _formation = a.Formation;
            try { _mortality = a.CurrentMortalityState; } catch { _mortality = Agent.MortalityState.Mortal; }
            try { a.SetMortalityState(Agent.MortalityState.Invulnerable); } catch { }

            try { a.Health = a.HealthLimit; } catch { }
            Seen(a, a.HealthLimit);
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            try { a.Formation = null; } catch { }

            SOTOR.AbilitySystem.SotorAgentSide.Remember(a, _team);
            try { a.SetTeam(null, false); } catch { }
            try { a.AgentVisuals?.SetVisible(false); } catch { }
            _batsFrame = new MatrixFrame(a.LookRotation, a.GetChestGlobalPosition());
            try { _bats = GameEntity.Instantiate(Mission.Scene, BatsPrefab, _batsFrame); } catch { }
            try { a.GetComponent<StatusEffectComponent>()?.RunStatusEffect(MistFog, a, HideFor, false); } catch { }
            try
            {
                int id = SoundEvent.GetEventIdFromString(BatsSound);
                if (id >= 0) { _batsSound = SoundEvent.CreateEvent(id, Mission.Scene); _batsSound?.SetPosition(a.Position); _batsSound?.Play(); }
            }
            catch { }
            _hide = HideSpot(a.Position);
            try { a.TeleportToPosition(_hide); } catch { }
            Hold(a, _hide);
            bool againstYou = false;
            try { Team mine = Agent.Main?.Team; againstYou = _team != null && mine != null && _team.IsEnemyOf(mine); } catch { }
            if (againstYou) Taunt(a, VanishLines, ref _lastVanishLine);
            SotorLog.Info($"Countess's mist: she bursts into bats ({why}; {_uses} of {MaxUses}), hiding {_hide.Distance(Agent.Main?.Position ?? _hide):0} m from you for {HideFor:0} s.");
        }

        private void TickAway(float dt)
        {
            Agent a = _her;
            if (a == null || !a.IsActive()) { _away = false; ClearBats(); return; }
            if (_bats != null)
            {
                Vec3 to = _hide + new Vec3(0f, 0f, BatsHeight);
                Vec3 step = to - _batsFrame.origin;
                float left = step.Length, move = BatsSpeed * dt;
                if (left <= move + 0.05f) ClearBats();
                else
                {
                    step.Normalize();
                    _batsFrame.origin += step * move;
                    try { _batsFrame.rotation = Mat3.CreateMat3WithForward(step); } catch { }
                    try { _bats.SetGlobalFrame(_batsFrame); } catch { }
                    try { _batsSound?.SetPosition(_batsFrame.origin); } catch { }
                }
            }
            if (Mission.CurrentTime - _awayAt >= HideFor) Return(a);
        }

        private void Return(Agent a)
        {
            _away = false;
            ClearBats();
            Vec3 at = ReturnSpot(a);
            try { a.TeleportToPosition(at); } catch { }
            try { a.DisableScriptedMovement(); } catch { }
            try { a.Health = a.HealthLimit; } catch { }
            Seen(a, a.HealthLimit);
            float winds = 0f;
            try
            {
                Hero hero = a.GetHero();
                if (hero != null && hero.GetExtendedInfo() != null)
                {
                    float before = hero.GetWindsOfMagic();
                    hero.AddWindsOfMagic(Math.Min(hero.GetMaxWindsOfMagic() - before, hero.GetMaxWindsOfMagic() * WindsShare));
                    winds = hero.GetWindsOfMagic() - before;
                }
            }
            catch { }
            try { a.AgentVisuals?.SetVisible(true); } catch { }
            SOTOR.AbilitySystem.SotorAgentSide.Forget(a);
            try { if (_team != null) a.SetTeam(_team, true); } catch { }
            try { if (_formation != null && _formation.Team == _team) a.Formation = _formation; } catch { }
            try { a.SetMortalityState(_mortality); } catch { }
            try { a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack); } catch { }
            try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            Burst(a);
            SotorLog.Info($"Countess's mist: she reforms {at.Distance(Agent.Main?.Position ?? at):0.0} m from you ({a.Health:0}/{a.HealthLimit:0} hp, +{winds:0} Winds).");
        }

        private Vec3 HideSpot(Vec3 from)
        {
            Agent me = Agent.Main;
            Vec3 eye = me != null ? me.Position + new Vec3(0f, 0f, 1.6f) : from;
            Vec2 away = me != null ? (from.AsVec2 - me.Position.AsVec2) : Vec2.Forward;
            if (away.LengthSquared < 0.01f) away = Vec2.Forward;
            away.Normalize();
            Vec3 best = from;
            float bestScore = float.MinValue;
            foreach (float dist in new[] { HideDist, HideDist * 0.75f, HideDist * 0.5f })
            {
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * (float)Math.PI / 6f;
                    Vec2 d = away;
                    d.RotateCCW(ang);
                    Vec3 p = Ground(from + new Vec3(d.x * dist, d.y * dist, 0f), from.z);
                    if (!p.IsValid || !OnNavMesh(p)) continue;
                    float fromYou = me != null ? p.AsVec2.Distance(me.Position.AsVec2) : dist;
                    if (fromYou < 8f) continue;
                    bool hidden = false;
                    try
                    {
                        Vec3 target = p + new Vec3(0f, 0f, 1.2f);
                        if (Mission.Scene.RayCastForClosestEntityOrTerrain(eye, target, out float hit, out _, out _, 0.1f, (BodyFlags)79617))
                            hidden = hit < eye.Distance(target) - 0.5f;
                    }
                    catch { }
                    float score = fromYou + (hidden ? 100f : 0f);
                    if (score > bestScore) { bestScore = score; best = p; }
                }
                if (bestScore >= 100f) break;
            }
            return best;
        }

        private Vec3 ReturnSpot(Agent her)
        {
            Agent me = Agent.Main;
            if (me == null || !me.IsActive()) return _hide;
            Vec2 look = me.LookDirection.AsVec2;
            if (look.LengthSquared < 0.01f) look = Vec2.Forward;
            look.Normalize();
            foreach (float ang in new[] { (float)Math.PI, (float)Math.PI * 0.75f, (float)Math.PI * 1.25f, (float)Math.PI * 0.5f, (float)Math.PI * 1.5f })
            {
                Vec2 d = look;
                d.RotateCCW(ang);
                Vec3 p = Ground(me.Position + new Vec3(d.x * ReturnBehind, d.y * ReturnBehind, 0f), me.Position.z);
                if (p.IsValid && OnNavMesh(p)) return p;
            }
            return _hide;
        }

        private Vec3 Ground(Vec3 p, float level)
        {
            try
            {
                Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, new Vec3(p.x, p.y, level + 0.6f), false).GetGroundVec3();
                return g.IsValid && Math.Abs(g.z - level) < 2.5f ? g : Vec3.Invalid;
            }
            catch { return Vec3.Invalid; }
        }

        private bool OnNavMesh(Vec3 p)
        {
            try
            {
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
                return r.IsValid();
            }
            catch { return false; }
        }

        private void Hold(Agent a, Vec3 at)
        {
            try
            {
                var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                a.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack);
            }
            catch { }
        }

        private void Burst(Agent a)
        {
            ClearBurst();
            try
            {
                _burst = GameEntity.Instantiate(Mission.Scene, BatsPrefab, new MatrixFrame(a.LookRotation, a.GetChestGlobalPosition()));
                _burstUntil = Mission.CurrentTime + ReturnBurstFor;
            }
            catch { }
            try
            {
                int id = SoundEvent.GetEventIdFromString(BatsSound);
                if (id >= 0) Mission.MakeSound(id, a.Position, false, true, -1, -1);
            }
            catch { }
        }

        private void TickBurst()
        {
            if (_burst != null && Mission.CurrentTime >= _burstUntil) ClearBurst();
        }

        private void ClearBurst()
        {
            try { _burst?.Remove(0); } catch { }
            _burst = null;
        }

        private void ClearBats()
        {
            try { _bats?.Remove(0); } catch { }
            _bats = null;
            try { _batsSound?.Stop(); _batsSound?.Release(); } catch { }
            _batsSound = null;
        }

        private static void Taunt(Agent who, string[] ids, ref int last)
        {
            try
            {
                int pick = MBRandom.RandomInt(ids.Length);
                if (ids.Length > 1 && pick == last) pick = (pick + 1) % ids.Length;
                last = pick;
                TextObject line = SotorText.GetObject(ids[pick]);
                MBInformationManager.AddQuickInformation(line, 2800, who.Character);

                SotorVoiceActingCompat.Speak(null, who.Character as CharacterObject, line.ToString());
            }
            catch { }
        }
    }
}
