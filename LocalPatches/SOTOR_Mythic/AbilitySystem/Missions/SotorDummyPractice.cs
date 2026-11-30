using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorDummyPractice
    {
        internal const float DummyReach = 1.25f;
        private const float ReadyTime = 0.35f;
        private const int BurstMin = 3, BurstMax = 5;
        private const float SwingGapMin = 1.6f, SwingGapMax = 2.6f, RestMin = 6f, RestMax = 12f;
        private const float ContactTime = 0.2f, DummyHitHeight = 1.2f;
        private const string DummyHitSound = "event:/mission/combat/impact/metal_weapon/straw";
        private const float AttackMin = 5f, AttackMax = 9f, NoSwingGiveUp = 4f;
        private const float HomeReach = 0.6f, WalkAgain = 2f;

        private readonly string _where;
        private Agent _agent;

        public Vec3 Home, Dummy;
        public GameEntity Target;
        public Vec2 Face = new Vec2(-1f, 0f);
        public bool Faced;
        public float SwingIn = 1.5f;

        public bool WalkHome;

        private float _releaseIn = -1f, _contactIn = -1f, _walkIn;
        private string _release, _blocked;
        private int _burst;
        private bool _native = true, _attacking, _sawSwing;
        private float _attackLeft, _attackWaited;

        internal SotorDummyPractice(string where)
        {
            _where = where;
        }

        public Agent Agent
        {
            get => _agent;
            set
            {
                if (ReferenceEquals(value, _agent)) return;
                _agent = value;
                _attacking = false;
                _releaseIn = _contactIn = -1f;
                Faced = false;
                _walkIn = 0f;
            }
        }

        public bool Attacking => _attacking;

        public void Stop(string why)
        {
            try
            {
                if (_attacking && _agent != null && _agent.IsActive()) StopAttack(_agent, why);
            }
            catch { }
            _attacking = false;
            _releaseIn = _contactIn = -1f;
        }

        public bool Tick(float dt, bool held, bool talking)
        {
            Agent r = _agent;
            if (r == null || !r.IsActive() || talking || held)
            {

                _releaseIn = -1f;
                _contactIn = -1f;
                if (_attacking && r != null && r.IsActive()) StopAttack(r, "a talk");
                if (talking) Faced = false;
                return true;
            }
            if (_attacking)
            {
                TickAttack(r, dt);
                return true;
            }
            try
            {
                if (r.Position.AsVec2.Distance(Home.AsVec2) > HomeReach)
                {
                    if (WalkHome && r.GetCurrentVelocity().LengthSquared <= 0.04f)
                    {
                        _walkIn -= dt;
                        if (_walkIn <= 0f)
                        {
                            _walkIn = WalkAgain;
                            var to = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, Home, false);
                            r.SetScriptedPositionAndDirection(ref to, Face.RotationInRadians, false,
                                Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
                        }
                    }
                    Faced = false;
                    return true;
                }
                if (r.GetCurrentVelocity().LengthSquared > 0.04f) return true;
                if (!Faced)
                {

                    var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, Home, false);
                    r.SetScriptedPositionAndDirection(ref pos, Face.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
                    Faced = true;
                    SwingIn = Math.Max(SwingIn, 1.5f);
                    return true;
                }

                if (_native && Target != null)
                {
                    SwingIn -= dt;
                    if (SwingIn <= 0f) StartAttack(r);
                    return true;
                }
                if (_releaseIn >= 0f)
                {
                    _releaseIn -= dt;
                    if (_releaseIn < 0f && _release != null)
                    {
                        Swing(r, _release);
                        _contactIn = ContactTime;
                    }
                    return true;
                }
                if (_contactIn >= 0f)
                {

                    _contactIn -= dt;
                    if (_contactIn < 0f && _blocked != null)
                    {
                        Swing(r, _blocked);
                        HitDummy(Dummy);
                    }
                    return true;
                }
                SwingIn -= dt;
                if (SwingIn > 0f) return true;
                string hand = WieldBlade(r);
                if (hand == null)
                {
                    SwingIn = 1f;
                    return true;
                }
                if (_burst <= 0) _burst = MBRandom.RandomInt(BurstMin, BurstMax + 1);
                float roll = MBRandom.RandomFloat;
                string cut = roll < 0.35f ? "overswing" : roll < 0.6f ? "slashleft" : roll < 0.85f ? "slashright" : "thrust";
                Swing(r, "act_ready_" + cut + hand);
                _release = "act_release_" + cut + hand;
                _blocked = "act_blocked_" + cut + hand;
                _releaseIn = ReadyTime;
                _burst--;

                SwingIn = _burst > 0 ? SwingGapMin + MBRandom.RandomFloat * (SwingGapMax - SwingGapMin)
                                     : RestMin + MBRandom.RandomFloat * (RestMax - RestMin);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: a practice at the dummy failed ({ex.GetType().Name}): {ex.Message}; that one stops.");
                _agent = null;
                return false;
            }
        }

        private void StartAttack(Agent r)
        {
            try
            {
                r.DisableScriptedMovement();
                r.SetWatchState(Agent.WatchState.Alarmed);
#if BL13
                r.SetScriptedTargetEntity(Target);
#else
                r.SetScriptedTargetEntity(Target.WeakEntity);
#endif
                _attacking = true;
                _sawSwing = false;
                _attackWaited = 0f;
                _attackLeft = AttackMin + MBRandom.RandomFloat * (AttackMax - AttackMin);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: {r.Name}'s attack on the dummy failed ({ex.GetType().Name}): {ex.Message}; the animations instead.");
                _native = false;
                _attacking = false;
                SwingIn = 1f;
            }
        }

        private void TickAttack(Agent r, float dt)
        {
            Agent.ActionCodeType t = r.GetCurrentActionType(1);
            if (t == Agent.ActionCodeType.ReadyMelee || t == Agent.ActionCodeType.ReleaseMelee) _sawSwing = true;
            _attackWaited += dt;
            if (!_sawSwing && _attackWaited > NoSwingGiveUp)
            {

                SotorLog.Info($"{_where}: {r.Name} never swung at the dummy in {NoSwingGiveUp} s; the practice animations instead.");
                _native = false;
                StopAttack(r, "no swing");
                SwingIn = 1f;
                return;
            }
            _attackLeft -= dt;
            if (_attackLeft <= 0f) StopAttack(r, "the burst's end");
        }

        private void StopAttack(Agent r, string why)
        {
            _attacking = false;
            try
            {
                r.DisableScriptedCombatMovement();
                r.SetWatchState(Agent.WatchState.Patrolling);
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, Home, false);
                r.SetScriptedPositionAndDirection(ref pos, Face.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
                Faced = true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: stopping {r.Name}'s attack ({why}) failed ({ex.GetType().Name}): {ex.Message}");
            }
            SwingIn = RestMin + MBRandom.RandomFloat * (RestMax - RestMin);
        }

        private static void Swing(Agent a, string action)
        {
            a.SetActionChannel(1, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
        }

        private static int _dummyHitId = -2;

        private void HitDummy(Vec3 dummy)
        {
            if (dummy == Vec3.Zero) return;
            try
            {
                if (_dummyHitId == -2) _dummyHitId = SoundEvent.GetEventIdFromString(DummyHitSound);
                if (_dummyHitId < 0) return;
                SoundEvent hit = SoundEvent.CreateEvent(_dummyHitId, Mission.Current.Scene);
                hit.SetPosition(dummy + new Vec3(0f, 0f, DummyHitHeight));
                hit.Play();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the dummy's hit sound failed ({ex.GetType().Name}): {ex.Message}");
                _dummyHitId = -1;
            }
        }

        private static string WieldBlade(Agent a)
        {
            ItemObject held = a.WieldedWeapon.Item;
            if (held != null)
            {
                if (held.ItemType == ItemObject.ItemTypeEnum.TwoHandedWeapon) return "_2h";
                if (held.ItemType == ItemObject.ItemTypeEnum.OneHandedWeapon) return "_1h";
            }
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
            {
                ItemObject item = a.Equipment[i].Item;
                if (item == null || (item.ItemType != ItemObject.ItemTypeEnum.TwoHandedWeapon && item.ItemType != ItemObject.ItemTypeEnum.OneHandedWeapon)) continue;
                a.TryToWieldWeaponInSlot(i, Agent.WeaponWieldActionType.WithAnimation, false);
                return null;
            }
            return null;
        }

        internal static float ReachOf(CharacterObject c, Equipment gear = null)
        {
            float best = 0f;
            try
            {
                Equipment e = gear ?? c?.FirstBattleEquipment;
                if (e == null) return DummyReach;
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                {
                    ItemObject item = e[i].Item;
                    if (item == null || (item.ItemType != ItemObject.ItemTypeEnum.TwoHandedWeapon && item.ItemType != ItemObject.ItemTypeEnum.OneHandedWeapon)) continue;
                    int cm = item.WeaponComponent?.PrimaryWeapon?.WeaponLength ?? 0;
                    best = Math.Max(best, 0.5f + cm / 100f * 0.75f);
                }
            }
            catch { }
            return best > 0f ? best : DummyReach;
        }

        internal static Vec3 PracticeSpot(Vec3 dummy, Vec2 face, float z, float reach = DummyReach)
        {
            Vec2 at = dummy.AsVec2 - face * reach;
            return new Vec3(at.x, at.y, z);
        }

        internal static Vec2 YardFacing(IList<GameEntity> dummies, Vec3 from)
        {
            if (dummies == null || dummies.Count == 0) return new Vec2(-1f, 0f);
            Vec2 toFirst = Norm(dummies[0].GlobalPosition.AsVec2 - from.AsVec2);
            if (dummies.Count < 2) return toFirst;
            Vec2 row = dummies[1].GlobalPosition.AsVec2 - dummies[0].GlobalPosition.AsVec2;
            if (row.x * row.x + row.y * row.y < 0.01f) return toFirst;
            Vec2 face = Norm(new Vec2(-row.y, row.x));
            return face.x * toFirst.x + face.y * toFirst.y >= 0f ? face : new Vec2(-face.x, -face.y);
        }

        private static Vec2 Norm(Vec2 v)
        {
            float l = v.Length;
            return l > 0.0001f ? new Vec2(v.x / l, v.y / l) : new Vec2(-1f, 0f);
        }
    }
}
