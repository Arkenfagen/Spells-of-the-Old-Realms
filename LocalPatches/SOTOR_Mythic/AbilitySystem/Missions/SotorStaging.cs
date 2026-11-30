using System;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorFade
    {
        private const float OutTime = 0.8f, BlackTime = 1.2f, InTime = 1.5f;
        private readonly string _where;
        private Action _inBlack, _after;
        private int _stage;
        private float _t;

        internal SotorFade(string where)
        {
            _where = where;
        }

        internal bool Busy => _stage != 0;

        internal void Through(Action inBlack, Action after)
        {
            _inBlack = inBlack;
            _after = after;
            _stage = 1;
            _t = 0f;
        }

        internal void Tick(float dt)
        {
            if (_stage == 0) return;
            _t += dt;
            switch (_stage)
            {
                case 1:
                    Fade(true, OutTime);
                    _stage = 2;
                    _t = 0f;
                    break;
                case 2:
                    if (_t < OutTime + 0.1f) break;
                    try { _inBlack?.Invoke(); } catch (Exception ex) { SotorLog.Warn($"{_where}: a step in the dark failed ({ex.GetType().Name}): {ex.Message}"); }
                    _stage = 3;
                    _t = 0f;
                    break;
                case 3:
                    if (_t < BlackTime) break;
                    Fade(false, InTime);
                    _stage = 4;
                    _t = 0f;
                    break;
                case 4:
                    if (_t < InTime * 0.5f) break;
                    _stage = 0;
                    Action after = _after;
                    _inBlack = _after = null;
                    try { after?.Invoke(); } catch (Exception ex) { SotorLog.Warn($"{_where}: a step after the fade failed ({ex.GetType().Name}): {ex.Message}"); }
                    break;
            }
        }

        private void Fade(bool toBlack, float seconds)
        {
            try
            {
#if BL13
                var view = Mission.Current?.GetMissionBehavior<TaleWorlds.MountAndBlade.View.MissionViews.MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(seconds); else view?.BeginFadeIn(seconds);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(seconds); else ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"{_where}: the fade failed ({ex.GetType().Name}): {ex.Message}"); }
        }
    }

    internal sealed class SotorExecution
    {
        private enum Stage { Approach, Raise, Strike, Fallen, Done }
        private const float Beside = 1.15f, WalkFor = 2.5f, RaiseFor = 0.6f, StrikeFor = 0.45f, AfterFall = 2.2f;
        private static readonly string[] StrikeSounds = { "event:/mission/combat/cut/high", "event:/mission/combat/impact/metal_weapon/flesh" };

        private readonly Agent _killer, _victim;
        private readonly Action _done;
        private readonly string _where;
        private Stage _stage = Stage.Approach;
        private float _t;
        private Vec3 _spot;
        private bool _twoHanded;

        private SotorExecution(Agent killer, Agent victim, Action done, string where)
        {
            _killer = killer;
            _victim = victim;
            _done = done;
            _where = where;
        }

        internal bool Running => _stage != Stage.Done;

        internal static SotorExecution Begin(Agent killer, Agent victim, Action done, string where)
        {
            var e = new SotorExecution(killer, victim, done, where);
            if (killer == null || !killer.IsActive() || victim == null || !victim.IsActive())
            {
                SotorLog.Warn($"{where}: no execution ({(killer == null || !killer.IsActive() ? "no killer" : "no victim")}); she dies where she stands.");
                e.Kill();
                e.Finish();
                return e;
            }
            try
            {
                Vec2 face = victim.LookDirection.AsVec2;
                face = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
                Vec2 side = new Vec2(-face.y, face.x);
                Vec2 rel = killer.Position.AsVec2 - victim.Position.AsVec2;
                if (side.x * rel.x + side.y * rel.y < 0f) side = -side;
                Vec3 want = victim.Position + new Vec3(side.x * Beside, side.y * Beside, 0f);
                e._spot = SotorTalkStaging.Ground(Mission.Current, want) ?? want;
                killer.Formation = null;
                killer.SetWatchState(Agent.WatchState.Patrolling);
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, e._spot, false);
                Vec2 toHer = (victim.Position - e._spot).AsVec2;
                killer.SetScriptedPositionAndDirection(ref pos, toHer.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
                SotorLog.Info($"{where}: {killer.Name} steps to {victim.Name}'s side for the execution.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{where}: the execution's approach failed ({ex.GetType().Name}): {ex.Message}");
                e._t = WalkFor;
            }
            return e;
        }

        internal void Tick(float dt)
        {
            if (_stage == Stage.Done) return;
            _t += dt;
            try
            {
                switch (_stage)
                {
                    case Stage.Approach:
                        if (!_killer.IsActive() || !_victim.IsActive()) { Kill(); Finish(); return; }
                        if (_killer.Position.AsVec2.Distance(_spot.AsVec2) > 0.4f && _t < WalkFor) return;
                        try { _killer.DisableScriptedMovement(); } catch { }
                        if (_killer.Position.AsVec2.Distance(_spot.AsVec2) > 0.6f) _killer.TeleportToPosition(_spot);
                        Turn(_killer, _victim.Position);
                        Draw();
                        Play(_twoHanded ? "act_ready_slashright_2h" : "act_ready_slashright_1h");
                        _stage = Stage.Raise;
                        _t = 0f;
                        return;
                    case Stage.Raise:
                        Turn(_killer, _victim.Position);
                        if (_t < RaiseFor) return;
                        Play(_twoHanded ? "act_release_slashright_2h" : "act_release_slashright_1h");
                        _stage = Stage.Strike;
                        _t = 0f;
                        return;
                    case Stage.Strike:
                        if (_t < StrikeFor) return;
                        Kill();
                        _stage = Stage.Fallen;
                        _t = 0f;
                        return;
                    case Stage.Fallen:
                        if (_t < AfterFall) return;
                        try { _killer.SetActionChannel(1, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
                        Finish();
                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the execution stumbled ({ex.GetType().Name}): {ex.Message}");
                Kill();
                Finish();
            }
        }

        private void Draw()
        {
            try
            {
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                {
                    MissionWeapon w = _killer.Equipment[i];
                    if (w.IsEmpty || w.CurrentUsageItem == null || !w.CurrentUsageItem.IsMeleeWeapon) continue;
                    WeaponClass c = w.CurrentUsageItem.WeaponClass;
                    _twoHanded = c == WeaponClass.TwoHandedSword || c == WeaponClass.TwoHandedAxe || c == WeaponClass.TwoHandedMace || c == WeaponClass.TwoHandedPolearm;
                    if (_killer.GetPrimaryWieldedItemIndex() != i)
                        _killer.TryToWieldWeaponInSlot(i, Agent.WeaponWieldActionType.Instant, false);
                    return;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"{_where}: the killer's blade could not be drawn ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void Play(string action)
        {
            try { _killer.SetActionChannel(1, ActionIndexCache.Create(action), true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); }
            catch (Exception ex) { SotorLog.Warn($"{_where}: {action} could not play ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static void Turn(Agent a, Vec3 toward)
        {
            Vec2 d = (toward - a.Position).AsVec2;
            if (d.LengthSquared < 0.01f) return;
            d = d.Normalized();
            a.LookDirection = new Vec3(d.x, d.y, 0f);
            a.SetMovementDirection(in d);
        }

        private void Kill()
        {
            if (_victim == null || !_victim.IsActive()) return;

            try
            {
                Vec3 chest = _victim.GetChestGlobalPosition();
                foreach (string sound in StrikeSounds)
                {
                    int id = SoundEvent.GetEventIdFromString(sound);
                    if (id >= 0) Mission.Current?.MakeSound(id, chest, false, true, -1, -1);
                }
            }
            catch (Exception ex) { SotorLog.Warn($"{_where}: the blow's sound failed ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                _victim.SetMortalityState(Agent.MortalityState.Mortal);
                Vec3 dir = _killer != null && _killer.IsActive() ? (_victim.Position - _killer.Position).NormalizedCopy() : -_victim.LookDirection;
                var blow = new Blow(_killer != null && _killer.IsActive() ? _killer.Index : _victim.Index)
                {
                    DamageType = DamageTypes.Cut,
                    BaseMagnitude = 10000f,
                    GlobalPosition = _victim.Position + new Vec3(0f, 0f, 1.4f),
                    Direction = dir,
                    SwingDirection = dir,
                    DamagedPercentage = 1f,
                    VictimBodyPart = BoneBodyPartType.Neck,
                };
                _victim.Die(blow, Agent.KillInfo.Invalid);
                SotorLog.Info($"{_where}: {_killer?.Name} executes {_victim.Name}.");
            }
            catch
            {
                try { _victim.FadeOut(true, false); } catch { }
            }
        }

        private void Finish()
        {
            if (_stage == Stage.Done) return;
            _stage = Stage.Done;
            try { _done?.Invoke(); } catch (Exception ex) { SotorLog.Warn($"{_where}: after the execution failed ({ex.GetType().Name}): {ex.Message}"); }
        }
    }
}
