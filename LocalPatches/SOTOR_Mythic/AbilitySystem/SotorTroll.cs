using System;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    internal static class SotorTroll
    {
        internal const string MonsterId = "sotor_troll";
        internal const float HitPoints = 640f;
        internal const string RegenerationEffect = "troll_regeneration";
        private const float RegenerationSeconds = 99999f, NeverDefends = 0.001f;

        internal static bool IsTroll(Agent agent) => agent?.Monster?.StringId == MonsterId;

        internal const float PhysicalAmp = 3.0f;

        internal const float AttackSpeed = 1.0f;

        internal const float FireWeakness = 0.5f;

        public static void AddInnateResist(Agent victim, float[] resistByType)
        {
            if (resistByType == null || !IsTroll(victim)) return;
            resistByType[(int)DamageType.Fire] -= FireWeakness;
        }

        public static float SpellFactor(Agent victim, DamageType type) => type == DamageType.Fire && IsTroll(victim) ? 1f + FireWeakness : 1f;

        internal static ItemObject HumanCopy(ItemObject item)
        {
            string id = item?.StringId;
            if (id == null || !id.Contains("troll") || id.EndsWith("_human", StringComparison.Ordinal)) return null;
            return TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(id + "_human");
        }

        public static void AddInnateAttack(Agent attacker, float[] ampByType)
        {
            if (ampByType == null || !IsTroll(attacker)) return;
            ampByType[(int)DamageType.Physical] += PhysicalAmp;
        }

        internal static void Prepare(Agent troll)
        {
            if (!IsTroll(troll)) return;
            try
            {
                troll.BaseHealthLimit = HitPoints;
                troll.HealthLimit = HitPoints;
                troll.Health = HitPoints;

                troll.SetAgentFlags(troll.GetAgentFlags() & ~AgentFlag.CanDefend & ~AgentFlag.CanRetreat);
                troll.Defensiveness = NeverDefends;
                bool regenerates = troll.GetComponent<StatusEffects.StatusEffectComponent>()?.RunStatusEffect(RegenerationEffect, troll, RegenerationSeconds, false) == true;
                troll.UpdateAgentProperties();
                troll.AddComponent(new SotorTrollBrain(troll));
                troll.SetHasOnAiInputSetCallback(true);

                MissionWeapon club = troll.Equipment[EquipmentIndex.Weapon0];
                string reach = club.IsEmpty || club.CurrentUsageItem == null ? "no weapon"
                    : $"{club.Item?.StringId} {club.CurrentUsageItem.WeaponLength} cm";
                SotorLog.Info($"Troll: {HitPoints:0} hit points, unstoppable, never blocks, {(regenerates ? "regenerates" : "NO regeneration (status effect missing)")} (TOR's troll); {reach}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troll: not made TOR's ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    internal sealed class SotorTrollBrain : AgentComponent
    {
        private const float HoldMost = 0.5f, ReadyHold = 0.15f, SwingGap = 0.4f;
        private float _heldSince = -1f, _readySince = -1f, _nextForcedAt;
        private Agent.MovementControlFlag _forced;
        private bool _leftNext;
        internal bool EnemyNear;

        internal bool Stomping;

        internal bool WantsRoom;
        internal int SwingsLetGo, StepsBackDropped, SwingsForced, KeysHeldForStomp;

        public SotorTrollBrain(Agent agent) : base(agent) { }

        public override void OnAIInputSet(ref Agent.EventControlFlag eventFlag, ref Agent.MovementControlFlag movementFlag, ref Vec2 inputVector)
        {
            float now = Mission.Current?.CurrentTime ?? 0f;
            bool wantsBack = inputVector.y < 0f;
            if (wantsBack)
            {
                inputVector = new Vec2(inputVector.x, 0f);
                StepsBackDropped++;
                if (EnemyNear) WantsRoom = true;
            }
            if (Stomping)
            {
                if ((movementFlag & (Agent.MovementControlFlag.AttackMask | Agent.MovementControlFlag.DefendMask)) != 0) KeysHeldForStomp++;
                movementFlag &= ~(Agent.MovementControlFlag.AttackMask | Agent.MovementControlFlag.DefendMask);
                _forced = 0;
                _heldSince = _readySince = -1f;
                return;
            }
            bool attacking = (movementFlag & Agent.MovementControlFlag.AttackMask) != 0;

            if (_forced != 0 && !attacking)
            {
                movementFlag |= _forced;
                attacking = true;
            }
            else if (!attacking && wantsBack && EnemyNear && now >= _nextForcedAt)
            {
                _forced = _leftNext ? Agent.MovementControlFlag.AttackLeft : Agent.MovementControlFlag.AttackRight;
                _leftNext = !_leftNext;
                movementFlag |= _forced;
                attacking = true;
                if (++SwingsForced == 1) SotorLog.Info("Troll: a foe inside his swing; he swings instead of backing off (the beast's brain).");
            }
            if (!attacking)
            {
                _heldSince = _readySince = -1f;
                return;
            }
            if (_heldSince < 0f) _heldSince = now;
            if (!EnemyNear) return;
            Agent.ActionStage stage = Agent.GetCurrentActionStage(1);
            bool ready = stage == Agent.ActionStage.AttackReady || stage == Agent.ActionStage.AttackQuickReady;
            if (!ready)
            {

                _readySince = -1f;
                if (stage == Agent.ActionStage.AttackRelease) _forced = 0;
                return;
            }
            if (_readySince < 0f) _readySince = now;
            float hold = _forced != 0 ? ReadyHold : HoldMost;
            if (now - _readySince < hold) return;
            movementFlag &= ~Agent.MovementControlFlag.AttackMask;
            _heldSince = _readySince = -1f;
            if (_forced != 0) _nextForcedAt = now + SwingGap;
            _forced = 0;
            if (++SwingsLetGo == 1) SotorLog.Info($"Troll: held his raised swing with a foe at hand; let go (the beast's brain).");
        }
    }

    public class SotorTrollSmashMissionLogic : MissionLogic
    {
        private const float ClubReach = 1.6f;
        private const float RootReach = 1.6f, StillInput = 0.25f, RootSlack = 0.2f;
        private const string StompEffect = "troll_stomp";
        private const float CrushAfter = 0.3f;
        private const int SwingLogLines = 40;

        private const float SwarmRadius = 2.2f, SwarmEvery = 4f, StompAt = 0.5f, StompGiveUp = 3f;
        private const int SwarmCount = 3;
        private const string StompAction = "act_lhm_stomp_attack_down_troll";
        private readonly System.Collections.Generic.Dictionary<Agent, float> _nextSwarm = new System.Collections.Generic.Dictionary<Agent, float>();

        private readonly System.Collections.Generic.List<(Agent Troll, float At)> _swarmSmashes = new System.Collections.Generic.List<(Agent, float)>();
        private int _swarmStomps, _stompsDropped;
        private bool _stompTimed;
        private static int _stompIndex = -2;

        private static int StompIndex
        {
            get
            {
                if (_stompIndex == -2) _stompIndex = ActionIndexCache.Create(StompAction).Index;
                return _stompIndex;
            }
        }

        private readonly System.Collections.Generic.Dictionary<Agent, Vec3> _stood = new System.Collections.Generic.Dictionary<Agent, Vec3>();

        private readonly System.Collections.Generic.Dictionary<Agent, (Agent Troll, float At)> _guarded =
            new System.Collections.Generic.Dictionary<Agent, (Agent, float)>();
        private int _swingLines, _shovesUndone, _crushes;
        private bool _rootLogged;

        private const float AtProgress = 0.5f;
        private const sbyte Bone = 7;
        private const string Effect = "troll_smash";
        private static readonly System.Collections.Generic.HashSet<string> Actions = new System.Collections.Generic.HashSet<string>
        {
            "act_lhm_stomp_attack_down_troll",
            "act_quick_release_slashleft_2h_troll", "act_release_slashleft_2h_troll",
            "act_quick_release_slashleft_2h_left_stance_troll", "act_release_slashleft_2h_left_stance_troll",
            "act_quick_release_slashright_2h_troll", "act_release_slashright_2h_troll",
            "act_quick_release_slashright_2h_left_stance_troll", "act_release_slashright_2h_left_stance_troll",
        };

        private readonly System.Collections.Generic.Dictionary<Agent, (int Action, bool Fired)> _trolls =
            new System.Collections.Generic.Dictionary<Agent, (int, bool)>();
        private readonly System.Collections.Generic.List<Agent> _order = new System.Collections.Generic.List<Agent>();
        private bool _logged;

        private const float SlowEvery = 0.25f;
        private float _slowIn;
        private readonly MBList<Agent> _near = new MBList<Agent>();
        private static System.Collections.Generic.HashSet<int> _actionIndices;

        private static System.Collections.Generic.HashSet<int> ActionIndices
        {
            get
            {
                if (_actionIndices != null) return _actionIndices;
                _actionIndices = new System.Collections.Generic.HashSet<int>();
                foreach (string name in Actions)
                {
                    int index = ActionIndexCache.Create(name).Index;
                    if (index != ActionIndexCache.act_none.Index) _actionIndices.Add(index);
                }
                return _actionIndices;
            }
        }

        private readonly System.Collections.Generic.List<Agent> _pickedUp = new System.Collections.Generic.List<Agent>();

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            Mission.OnItemPickUp += OnItemPickUp;
        }

        public override void OnRemoveBehavior()
        {
            Mission.OnItemPickUp -= OnItemPickUp;
            base.OnRemoveBehavior();
        }

        private void OnItemPickUp(Agent agent, SpawnedItemEntity item)
        {
            if (agent != null && !SotorTroll.IsTroll(agent) && !_pickedUp.Contains(agent)) _pickedUp.Add(agent);
        }

        private static bool HoldsTrollWeapon(Agent agent)
        {
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                MissionWeapon held = agent.Equipment[slot];
                if (!held.IsEmpty && SotorTroll.HumanCopy(held.Item) != null) return true;
            }
            return false;
        }

        private void SwapPickedUp()
        {
            foreach (Agent agent in _pickedUp)
            {
                if (agent == null || !agent.IsActive()) continue;
                try
                {
                    for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                    {
                        MissionWeapon held = agent.Equipment[slot];
                        ItemObject copy = held.IsEmpty ? null : SotorTroll.HumanCopy(held.Item);
                        if (copy == null) continue;
                        bool wielded = agent.GetPrimaryWieldedItemIndex() == slot;
                        MissionWeapon replacement = new MissionWeapon(copy, held.ItemModifier, agent.Origin?.Banner);
                        agent.RemoveEquippedWeapon(slot);
                        agent.EquipWeaponWithNewEntity(slot, ref replacement);
                        if (wielded) agent.TryToWieldWeaponInSlot(slot, Agent.WeaponWieldActionType.Instant, false);
                        SotorLog.Info($"Troll: {agent.Name} picked up the troll's {held.Item.StringId}; it is a man's {copy.StringId} now.");
                    }
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Troll: a picked-up weapon could not be swapped ({ex.GetType().Name}): {ex.Message}");
                }
            }
            _pickedUp.Clear();
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            if (!SotorTroll.IsTroll(agent)) return;
            _trolls[agent] = (-1, false);
            if (!_order.Contains(agent)) _order.Add(agent);
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            _guarded.Remove(affectedAgent);
            if (!_trolls.Remove(affectedAgent)) return;
            _order.Remove(affectedAgent);
            _stood.Remove(affectedAgent);
            SotorTrollBrain brain = affectedAgent.GetComponent<SotorTrollBrain>();
            string mind = brain != null ? $", {brain.SwingsLetGo} held swing(s) let go, {brain.StepsBackDropped} step(s) back dropped, {brain.SwingsForced} swing(s) in place of a step back, {brain.KeysHeldForStomp} attack/guard key(s) held off a stomp" : ", no beast's brain";

            SotorLog.Info($"Troll: killed by {affectorAgent?.Name ?? "nobody"} ({affectorAgent?.Character?.StringId ?? "-"}){(affectorAgent != null && affectorAgent.IsMainAgent ? " (you)" : "")}, {agentState}, the blow {blow.InflictedDamage} ({blow.DamageType}).");
            SotorLog.Info($"Troll: down; {_shovesUndone} shove(s) undone, {_crushes} guard(s) smashed through, {_swarmStomps} swarm stomp(s) ({_stompsDropped} cut short){mind}.");
            Wounds(affectedAgent, "down");
        }

        private const int HitLines = 40;
        private sealed class Taken { public float Damage, Absorbed, YourDamage; public int Hits, YourHits; }
        private readonly System.Collections.Generic.Dictionary<Agent, Taken> _taken = new System.Collections.Generic.Dictionary<Agent, Taken>();
        private int _hitLines;

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon,
            in Blow blow, in AttackCollisionData attackCollisionData)
        {
            if (affectedAgent == null || !SotorTroll.IsTroll(affectedAgent)) return;
            try
            {
                if (!_taken.TryGetValue(affectedAgent, out Taken t)) _taken[affectedAgent] = t = new Taken();
                t.Damage += blow.InflictedDamage;
                t.Absorbed += blow.AbsorbedByArmor;
                t.Hits++;
                bool yours = affectorAgent != null && affectorAgent.IsMainAgent;
                if (yours) { t.YourDamage += blow.InflictedDamage; t.YourHits++; }
                if (_hitLines >= HitLines) return;
                _hitLines++;
                string weapon = affectorWeapon.IsEmpty ? "no weapon" : affectorWeapon.Item?.StringId ?? "?";
                SotorLog.Debug($"Troll hit: {affectorAgent?.Name ?? "?"}{(yours ? " (you)" : "")} with {weapon}, {blow.InflictedDamage} (armor took {blow.AbsorbedByArmor:0}), his health {affectedAgent.Health:0} of {affectedAgent.HealthLimit:0}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troll hit note failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Wounds(Agent troll, string when)
        {
            if (troll == null || !_taken.TryGetValue(troll, out Taken t)) return;
            _taken.Remove(troll);
            float lost = SotorTroll.HitPoints - Math.Max(0f, troll.Health);
            float healed = Math.Max(0f, t.Damage - lost);
            SotorLog.Info($"Troll ({when}): took {t.Damage:0} from {t.Hits} hit(s) (armor took {t.Absorbed:0} more), {t.YourDamage:0} of it yours from {t.YourHits}; "
                          + $"health {Math.Max(0f, troll.Health):0} of {SotorTroll.HitPoints:0}, so he healed about {healed:0} meanwhile.");
        }

        protected override void OnEndMission()
        {
            foreach (Agent troll in new System.Collections.Generic.List<Agent>(_taken.Keys)) Wounds(troll, "the mission's end");
            foreach (var (sound, _, _) in _sounds) Release(sound);
            _sounds.Clear();
            base.OnEndMission();
        }

        public override void OnMeleeHit(Agent attacker, Agent victim, bool isCanceled, AttackCollisionData collisionData)
        {
            try
            {
                if (victim == null || !victim.IsHuman || !SotorTroll.IsTroll(attacker)) return;
                CombatCollisionResult result = collisionData.CollisionResult;
                bool guarded = result == CombatCollisionResult.Parried || result == CombatCollisionResult.Blocked
                               || result == CombatCollisionResult.ChamberBlocked;
                if (guarded) _guarded[victim] = (attacker, Mission.CurrentTime + CrushAfter);
                else if (result == CombatCollisionResult.StrikeAgent)
                {
                    _guarded.Remove(victim);

                    float blowRaw = collisionData.InflictedDamage + collisionData.AbsorbedByArmor;
                    if (blowRaw > 0f) _lastSwingRaw[attacker] = blowRaw;
                }
                if (_swingLines >= SwingLogLines) return;
                _swingLines++;
                SotorLog.Debug($"Troll swing: {victim.Name} {result}{(isCanceled ? " (canceled)" : "")}{(collisionData.AttackBlockedWithShield ? " on a shield" : "")}, "
                              + $"damage {collisionData.InflictedDamage} (armor took {collisionData.AbsorbedByArmor}), health {victim.Health:0}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troll swing note failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionTick(float dt)
        {
            Agent you = Agent.Main;
            if (you != null && you.IsActive() && !SotorTroll.IsTroll(you) && !_pickedUp.Contains(you) && HoldsTrollWeapon(you)) _pickedUp.Add(you);
            if (_pickedUp.Count > 0) SwapPickedUp();
            if (_sounds.Count > 0) FollowSounds();
            if (_order.Count == 0) return;
            if (_guarded.Count > 0) SmashThroughGuards();
            if (_swarmSmashes.Count > 0) DropCutStomps();
            _slowIn -= dt;
            bool slow = _slowIn <= 0f;
            if (slow) _slowIn = SlowEvery;
            for (int t = _order.Count - 1; t >= 0; t--)
            {
                Agent troll = _order[t];
                try
                {
                    if (troll == null || !troll.IsActive() || troll.IsFadingOut()) continue;

                    _near.Clear();
                    if (troll.Team != null) Mission.GetNearbyEnemyAgents(troll.Position.AsVec2, SwarmRadius, troll.Team, _near);
                    int atHand = 0, pressing = 0, underfoot = 0;
                    foreach (Agent a in _near)
                    {
                        if (a == null || !a.IsActive() || !a.IsHuman) continue;
                        pressing++;
                        float d2 = a.Position.AsVec2.DistanceSquared(troll.Position.AsVec2);
                        if (d2 < RootReach * RootReach) atHand++;
                        if (d2 < UnderfootReach * UnderfootReach) underfoot++;
                    }
                    Rooted(troll, atHand > 0);
                    SotorTrollBrain brain = troll.GetComponent<SotorTrollBrain>();
                    if (brain != null) brain.EnemyNear = pressing > 0;
                    if (slow)
                    {
                        Fearless(troll);
                        KeepOnGround(troll);
                        bool tooClose = brain != null && brain.WantsRoom;
                        if (brain != null) brain.WantsRoom = false;
                        Swarmed(troll, pressing, underfoot, tooClose);
                    }
                    int action = troll.GetCurrentAction(1).Index;
                    if (!ActionIndices.Contains(action)) continue;
                    var (was, fired) = _trolls[troll];
                    if (was != action)
                    {
                        _trolls[troll] = (action, false);
                        continue;
                    }

                    float at = action == StompIndex ? StompAt : AtProgress;
                    float progress = troll.GetCurrentActionProgress(1);
                    if (!fired && progress > at)
                    {
                        _trolls[troll] = (action, true);
                        Smash(troll);
                        if (action == StompIndex) HandsDown(troll);
                    }
                    else if (fired && progress < at)
                    {
                        _trolls[troll] = (action, false);
                    }
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Troll smash failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private void Smash(Agent troll)
        {
            Vec2 ahead = troll.LookDirection.AsVec2;
            if (ahead.LengthSquared < 0.01f) ahead = troll.GetMovementDirection();
            ahead = ahead.Normalized();
            Vec3 at = troll.Position + new Vec3(ahead.x, ahead.y, 0f) * ClubReach;
            at.z = Mission.Scene.GetGroundHeightAtPosition(at);
            if (Fire(troll, at) && !_logged)
            {
                _logged = true;
                SotorLog.Info($"Troll smash: the first at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}), {ClubReach:0.0} m ahead of him.");
            }
        }

        private bool Fire(Agent troll, Vec3 at, string effect = Effect)
        {
            TriggeredEffectTemplate template = TriggeredEffectManager.GetTemplate(effect);
            if (template == null)
            {
                if (!_logged) SotorLog.Warn($"Troll smash: no triggered effect {effect}.");
                _logged = true;
                return false;
            }
            new TriggeredEffect(template) { OwnerSpellName = "Troll smash" }.Trigger(at, Vec3.Up, troll);
            return true;
        }

        private static void Fearless(Agent troll)
        {
            CommonAIComponent ai = troll.GetComponent<CommonAIComponent>();
            if (ai != null)
            {
                if (ai.Morale < 100f) ai.Morale = 100f;
                if (ai.IsRetreating) ai.StopRetreating();
            }
            if (troll.IsRetreating()) troll.StopRetreating();

            AgentFlag flags = troll.GetAgentFlags();
            if ((flags & (AgentFlag.CanDefend | AgentFlag.CanRetreat)) != 0) troll.SetAgentFlags(flags & ~AgentFlag.CanDefend & ~AgentFlag.CanRetreat);
        }

        private void Rooted(Agent troll, bool enemyAtHand)
        {
            Vec3 now = troll.Position;
            if (!_stood.TryGetValue(troll, out Vec3 was))
            {
                _stood[troll] = now;
                return;
            }
            Vec2 moved = now.AsVec2 - was.AsVec2;
            if (moved.LengthSquared < 0.0001f || !enemyAtHand)
            {
                _stood[troll] = now;
                return;
            }
            Vec2 input = troll.MovementInputVector;
            Vec2 keep = Vec2.Zero;
            if (input.LengthSquared > StillInput * StillInput)
            {
                Vec2 forward = troll.GetMovementDirection();
                forward = forward.LengthSquared > 0.01f ? forward.Normalized() : troll.LookDirection.AsVec2.Normalized();
                Vec2 side = new Vec2(forward.y, -forward.x);
                Vec2 walk = forward * input.y + side * input.x;

                if (input.y < 0f) walk = Vec2.Zero;
                if (walk.LengthSquared > 0.0001f)
                {
                    walk = walk.Normalized();
                    float along = Vec2.DotProduct(moved, walk);
                    if (along > 0f) keep = walk * along;
                }
            }
            Vec2 cut = moved - keep;

            if (cut.LengthSquared < RootSlack * RootSlack)
            {
                _stood[troll] = new Vec3(was.x + keep.x, was.y + keep.y, now.z);
                return;
            }

            Vec3 to = new Vec3(was.x + keep.x, was.y + keep.y, was.z);
            float ground = NavMeshZ(to);
            if (!float.IsNaN(ground)) to.z = ground;
            troll.TeleportToPosition(to);
            _stood[troll] = to;
            _shovesUndone++;
            if (_rootLogged) return;
            _rootLogged = true;
            SotorLog.Info($"Troll: a shove undone ({cut.Length:0.00} m); he stands his ground.");
        }

        private const float UnderfootReach = 1.2f;

        private void Swarmed(Agent troll, int pressing, int underfoot, bool tooClose)
        {
            float now = Mission.CurrentTime;
            if (troll.IsPaused || (_nextSwarm.TryGetValue(troll, out float next) && now < next)) return;
            if (pressing < SwarmCount && underfoot == 0 && !tooClose) return;
            _nextSwarm[troll] = now + SwarmEvery;
            try
            {
                ActionIndexCache stomp = ActionIndexCache.Create(StompAction);
                if (stomp.Index == ActionIndexCache.act_none.Index) return;
                troll.SetActionChannel(1, stomp, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                SetStomping(troll, true);
                if (!_stompTimed)
                {
                    _stompTimed = true;
                    float length = MBActionSet.GetActionAnimationDuration(troll.ActionSet, stomp);
                    SotorLog.Debug($"Troll stomp: its animation runs {length:0.00} s; it comes down at {StompAt:P0}, {length * StompAt:0.00} s in.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troll stomp failed ({ex.GetType().Name}): {ex.Message}");
                return;
            }
            _swarmSmashes.Add((troll, now + StompGiveUp));
            _swarmStomps++;
            if (_swarmStomps <= 3)
                SotorLog.Info(pressing >= SwarmCount ? $"Troll: swarmed by {pressing} within {SwarmRadius:0.0} m; he stomps."
                    : underfoot > 0 ? $"Troll: {underfoot} right under him (within {UnderfootReach:0.0} m); he stomps."
                    : "Troll: a foe too close for his swing (his AI wants room); he stomps.");
        }

        private void DropCutStomps()
        {
            float now = Mission.CurrentTime;
            for (int i = _swarmSmashes.Count - 1; i >= 0; i--)
            {
                var (troll, giveUp) = _swarmSmashes[i];
                if (troll != null && troll.IsActive() && now < giveUp) continue;
                _swarmSmashes.RemoveAt(i);
                if (troll == null || !troll.IsActive()) continue;
                SetStomping(troll, false);
                if (++_stompsDropped <= 3)
                    SotorLog.Debug($"Troll stomp: cut short before his hands came down; no blow (now in action {troll.GetCurrentAction(1).Index}, the stomp's {StompIndex}).");
            }
        }

        private static void SetStomping(Agent troll, bool stomping)
        {
            SotorTrollBrain brain = troll.GetComponent<SotorTrollBrain>();
            if (brain != null) brain.Stomping = stomping;
        }

        private void HandsDown(Agent troll)
        {
            Vec3 feet = troll.Position;
            feet.z = Mission.Scene.GetGroundHeightAtPosition(feet);
            SmashSound(troll, feet);
            int stomp = -1;
            for (int i = 0; i < _swarmSmashes.Count; i++)
                if (_swarmSmashes[i].Troll == troll) stomp = i;
            if (stomp < 0) return;
            _swarmSmashes.RemoveAt(stomp);
            SetStomping(troll, false);
            try
            {
                Fire(troll, feet, StompEffect);
                StompBlows(troll, feet);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troll swarm smash failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string SmashSoundName = "sotor_troll_smash";
        private const float SoundFor = 1.5f;
        private int _smashSoundId = -2;
        private readonly System.Collections.Generic.List<(SoundEvent Sound, Agent Troll, float Until)> _sounds =
            new System.Collections.Generic.List<(SoundEvent, Agent, float)>();

        private void SmashSound(Agent troll, Vec3 feet)
        {
            try
            {
                if (_smashSoundId == -2)
                {
                    _smashSoundId = SoundEvent.GetEventIdFromString(SmashSoundName);
                    SotorLog.Info(_smashSoundId >= 0 ? $"Troll smash: its sound {SmashSoundName}." : $"Troll smash: no sound {SmashSoundName}.");
                }
                if (_smashSoundId < 0) return;
                SoundEvent sound = SoundEvent.CreateEvent(_smashSoundId, Mission.Scene);
                if (sound == null || !sound.IsValid) return;
                sound.SetPosition(feet);
                sound.Play();
                _sounds.Add((sound, troll, Mission.CurrentTime + SoundFor));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troll smash sound failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void FollowSounds()
        {
            float now = Mission.CurrentTime;
            for (int i = _sounds.Count - 1; i >= 0; i--)
            {
                var (sound, troll, until) = _sounds[i];
                if (now < until && sound != null && sound.IsValid)
                {
                    if (troll != null && troll.IsActive()) sound.SetPosition(troll.Position);
                    continue;
                }
                Release(sound);
                _sounds.RemoveAt(i);
            }
        }

        private static void Release(SoundEvent sound)
        {
            try
            {
                if (sound == null || !sound.IsValid) return;
                sound.Stop();
                sound.Release();
            }
            catch { }
        }

        private const float StompRadius = 2.5f, NoFalloff = 1000f;
        private readonly MBList<Agent> _stomped = new MBList<Agent>();
        private readonly Agent[] _one = new Agent[1];
        private int _stompLines;

        private const float RealToRated = 0.47f;
        private readonly System.Collections.Generic.Dictionary<Agent, float> _lastSwingRaw = new System.Collections.Generic.Dictionary<Agent, float>();

        private void StompBlows(Agent troll, Vec3 feet)
        {
            TriggeredEffectTemplate template = TriggeredEffectManager.GetTemplate(StompEffect);
            int swing = troll.WieldedWeapon.CurrentUsageItem?.SwingDamage ?? 0;
            if (template == null || swing <= 0 || troll.Team == null) return;
            float raw = _lastSwingRaw.TryGetValue(troll, out float landed) ? landed : swing * (1f + SotorTroll.PhysicalAmp) * RealToRated;
            _stomped.Clear();
            Mission.GetNearbyEnemyAgents(feet.AsVec2, StompRadius, troll.Team, _stomped);
            foreach (Agent victim in _stomped)
            {
                if (victim == null || !victim.IsActive() || !victim.IsHuman) continue;
                float armor = Math.Max(0f, victim.GetBaseArmorEffectivenessForBodyPart(BoneBodyPartType.Chest));
                int damage = (int)(raw * 100f / (100f + armor));
                _one[0] = victim;
                SotorDamageHelper.DamageAgents(_one, damage, damage, troll, template, true, feet, false, "Troll stomp", NoFalloff);
                if (_stompLines >= 6) continue;
                _stompLines++;
                SotorLog.Debug($"Troll stomp: {victim.Name} {victim.Position.AsVec2.Distance(feet.AsVec2):0.0} m out, armor {armor:0}: {damage} (a blow of {raw:0}, {(landed > 0f ? "his last landed swing" : $"his rated swing {swing} x {1f + SotorTroll.PhysicalAmp:0.#} x {RealToRated:0.##}")}).");
            }
        }

        private const float OffGround = 0.6f, OnGround = 0.35f, StuckFor = 1f;
        private readonly System.Collections.Generic.Dictionary<Agent, Vec3> _lastGround = new System.Collections.Generic.Dictionary<Agent, Vec3>();
        private readonly System.Collections.Generic.Dictionary<Agent, float> _offSince = new System.Collections.Generic.Dictionary<Agent, float>();
        private int _unstuck;

        private void KeepOnGround(Agent troll)
        {
            Vec3 at = troll.Position;
            float ground = NavMeshZ(at);
            float now = Mission.CurrentTime;
            if (!float.IsNaN(ground) && at.z - ground < OnGround)
            {
                _lastGround[troll] = at;
                _offSince.Remove(troll);
                return;
            }
            bool off = float.IsNaN(ground) || at.z - ground > OffGround;
            if (!off) return;
            if (!_offSince.TryGetValue(troll, out float since))
            {
                _offSince[troll] = now;
                return;
            }
            if (now - since < StuckFor || !_lastGround.TryGetValue(troll, out Vec3 back)) return;
            troll.TeleportToPosition(back);
            _offSince.Remove(troll);
            _unstuck++;
            if (_unstuck <= 3)
                SotorLog.Info($"Troll: off the ground {now - since:0.0} s at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}); back to ({back.x:0.0}, {back.y:0.0}, {back.z:0.0}).");
        }

        private float NavMeshZ(Vec3 at)
        {
            try
            {
                PathFaceRecord record = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref record, at, true);
                if (!record.IsValid()) return float.NaN;
                return new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false).GetNavMeshZ();
            }
            catch
            {
                return float.NaN;
            }
        }

        private void SmashThroughGuards()
        {
            if (_guarded.Count == 0) return;
            float now = Mission.CurrentTime;
            foreach (var kv in new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Agent, (Agent Troll, float At)>>(_guarded))
            {
                if (now < kv.Value.At) continue;
                _guarded.Remove(kv.Key);
                Agent blocker = kv.Key, troll = kv.Value.Troll;
                if (blocker == null || !blocker.IsActive() || troll == null || !troll.IsActive()) continue;
                try
                {
                    if (!Fire(troll, blocker.Position)) continue;
                    _crushes++;
                    if (_crushes <= 3) SotorLog.Info($"Troll: {blocker.Name} guarded his swing; it smashed through anyway.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Troll smash through a guard failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }
    }
}
