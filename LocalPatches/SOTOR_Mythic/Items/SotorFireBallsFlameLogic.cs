using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.Items
{

    public class SotorFireBallsFlameLogic : MissionLogic
    {
        private const string Flame = "psys_torch_fire_moving";
        private static readonly MatrixFrame InHand = new MatrixFrame(Mat3.Identity, new Vec3(0f, 0f, 0.03f));

        private sealed class HandFlame
        {
            public GameEntity Carrier;
            public ParticleSystem Particle;
        }

        private sealed class SlingFlame
        {

            public GameEntity HandCarrier, PouchCarrier;
            public ParticleSystem HandParticle, PouchParticle;
            public WeakGameEntity Sling;

            public bool HandOn, PouchOn, HandTried, PouchTried, Thrown, JustMade;
            public int PouchTries;
            public float RetryAt;
            public Agent.ActionStage Stage = Agent.ActionStage.NumActionStages;
            public int StagesLogged;
        }

        private readonly Dictionary<Agent, HandFlame> _hands = new Dictionary<Agent, HandFlame>();

        private readonly List<Agent> _slingers = new List<Agent>();
        private readonly Dictionary<Agent, SlingFlame> _slings = new Dictionary<Agent, SlingFlame>();
        private bool _slingLogged;

        private readonly List<Agent> _waiting = new List<Agent>();

        private readonly HashSet<Mission.Missile> _flying = new HashSet<Mission.Missile>();
        private float _lookIn;
        private bool _warned, _handLogged, _flightLogged;

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            if (agent == null || !agent.IsHuman) return;
            if (Carries(agent, SotorFireBallsItem.SlingId)) _slingers.Add(agent);
            if (!Carries(agent, SotorFireBallsItem.Id)) return;
            Agent who = agent;
            agent.OnAgentWieldedItemChange = (Action)Delegate.Combine(agent.OnAgentWieldedItemChange, (Action)(() => Wielded(who)));
            _waiting.Add(agent);
        }

        private static bool Carries(Agent agent, string id = null)
        {
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                MissionWeapon weapon = agent.Equipment[slot];
                if (id == null ? SotorFireBallsItem.Is(weapon) : !weapon.IsEmpty && weapon.Item?.StringId == id) return true;
            }
            return false;
        }

        public override void OnMissionTick(float dt)
        {
            if (_slingers.Count > 0) Spins(dt);
            if (_waiting.Count == 0 && _flying.Count == 0) return;
            _lookIn -= dt;
            if (_lookIn > 0f) return;
            _lookIn = 1f;
            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                Agent agent = _waiting[i];
                if (agent == null || !agent.IsActive() || _hands.ContainsKey(agent)) { _waiting.RemoveAt(i); continue; }
                Wielded(agent);
            }
            if (_flying.Count > 0) _flying.RemoveWhere(m => m == null || !Mission.MissilesList.Contains(m));
        }

        private void Wielded(Agent agent)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                bool holding = SotorFireBallsItem.Is(agent.WieldedWeapon);
                if (_hands.TryGetValue(agent, out HandFlame hand))
                {
                    hand.Particle?.SetEnable(holding);
                    return;
                }
                if (!holding || !OnBone(agent, agent.Monster?.MainHandItemBoneIndex ?? -1, out GameEntity carrier, out ParticleSystem particle)) return;
                _hands[agent] = new HandFlame { Carrier = carrier, Particle = particle };
                if (!_handLogged)
                {
                    _handLogged = true;
                    SotorLog.Info($"Fire Balls: a flame in {agent.Name}'s hand ({Flame}).");
                }
            }
            catch (Exception ex)
            {
                Warn($"the flame in {agent?.Name}'s hand failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool OnBone(Agent agent, sbyte bone, out GameEntity carrier, out ParticleSystem particle)
        {
            bool made = FlameOnBone(Mission.Scene, agent, bone, InHand, out carrier, out particle, out bool noParticle);
            if (noParticle) Warn($"no particle {Flame}");
            return made;
        }

        internal static bool FlameOnBone(Scene scene, Agent agent, sbyte bone, MatrixFrame at, out GameEntity carrier, out ParticleSystem particle,
            out bool noParticle)
        {
            carrier = null;
            particle = null;
            noParticle = false;
            Skeleton skeleton = agent?.AgentVisuals?.GetSkeleton();
            if (skeleton == null || !skeleton.IsValid || scene == null || bone < 0 || bone >= skeleton.GetBoneCount()) return false;
            carrier = GameEntity.CreateEmpty(scene, true, true, true);
            MatrixFrame frame = at;
            particle = ParticleSystem.CreateParticleSystemAttachedToEntity(Flame, carrier, ref frame);
            if (particle == null)
            {
                carrier.Remove(0);
                carrier = null;
                noParticle = true;
                return false;
            }
            agent.AgentVisuals.AddChildEntity(carrier);
            skeleton.AddComponentToBone(bone, particle);
            return true;
        }

        private void Spins(float dt)
        {
            for (int i = _slingers.Count - 1; i >= 0; i--)
            {
                Agent agent = _slingers[i];
                if (agent == null || !agent.IsActive())
                {
                    _slingers.RemoveAt(i);
                    continue;
                }
                try
                {
                    if (!_slings.TryGetValue(agent, out SlingFlame flame)) _slings[agent] = flame = new SlingFlame();
                    MissionWeapon sling = agent.WieldedWeapon;
                    bool fire = !sling.IsEmpty && sling.CurrentUsageItem?.WeaponClass == WeaponClass.Sling && FireLoaded(agent, sling);
                    Agent.ActionStage stage = fire ? agent.GetCurrentActionStage(1) : Agent.ActionStage.None;
                    Stages(agent, flame, stage);
                    bool inHand = stage == Agent.ActionStage.ReloadMidPhase || stage == Agent.ActionStage.ReloadLastPhase;
                    bool attack = stage == Agent.ActionStage.AttackReady || stage == Agent.ActionStage.AttackQuickReady
                                  || stage == Agent.ActionStage.AttackRelease;
                    if (!attack) flame.Thrown = false;
                    bool inSling = fire && !inHand && !flame.Thrown && (attack || Loaded(sling));
                    if (inHand && !flame.HandTried)
                    {
                        flame.HandTried = true;
                        if (OnBone(agent, agent.Monster?.OffHandItemBoneIndex ?? -1, out GameEntity carrier, out ParticleSystem particle))
                        {
                            flame.HandCarrier = carrier;
                            flame.HandParticle = particle;
                            particle.SetEnable(false);
                            SotorLog.Info($"Fire Balls: {agent.Name}'s stone burns in his hand as it comes out of the bag.");
                        }
                    }

                    if (fire)
                    {
                        WeakGameEntity weapon = WieldedEntity(agent);
                        if (flame.PouchTried && !(flame.Sling == weapon)) flame.PouchTries = 0;
                        bool again = flame.PouchParticle == null && flame.PouchTries < PouchTries && Mission.CurrentTime >= flame.RetryAt;
                        if (!flame.PouchTried || !(flame.Sling == weapon) || again) MakePouchFlame(agent, flame, weapon);
                    }
                    Switch(ref flame.HandOn, flame.HandParticle, inHand);
                    Switch(ref flame.PouchOn, flame.PouchParticle, inSling && !flame.JustMade);
                    flame.JustMade = false;
                }
                catch (Exception ex)
                {
                    Warn($"the flame on {agent.Name}'s sling failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private static void Switch(ref bool on, ParticleSystem particle, bool want)
        {
            if (particle == null || on == want) return;
            on = want;
            particle.SetEnable(want);
        }

        private static bool Loaded(MissionWeapon sling)
        {
            MissionWeapon loaded = sling.AmmoWeapon;
            return !loaded.IsEmpty && loaded.Item?.StringId == SotorFireBallsItem.SlingId;
        }

        private static bool FireLoaded(Agent agent, MissionWeapon sling)
        {
            MissionWeapon loaded = sling.AmmoWeapon;
            return loaded.IsEmpty ? Carries(agent, SotorFireBallsItem.SlingId) : loaded.Item?.StringId == SotorFireBallsItem.SlingId;
        }

        private void Stages(Agent agent, SlingFlame flame, Agent.ActionStage stage)
        {
            if (stage == flame.Stage) return;
            flame.Stage = stage;
            if (++flame.StagesLogged <= 12) SotorLog.Info($"Fire Balls: {agent.Name}'s sling stage {stage}.");
        }

        private static WeakGameEntity WieldedEntity(Agent agent)
        {
            EquipmentIndex slot = agent.GetPrimaryWieldedItemIndex();
            return slot == EquipmentIndex.None ? WeakGameEntity.Invalid : agent.GetWeaponEntityFromEquipmentSlot(slot);
        }

        private const int PouchTries = 6;
        private const float PouchRetry = 0.5f;

        private void MakePouchFlame(Agent agent, SlingFlame flame, WeakGameEntity weak)
        {
            flame.PouchTried = true;
            flame.Sling = weak;
            flame.PouchTries++;
            flame.RetryAt = Mission.CurrentTime + PouchRetry;
            if (flame.PouchParticle != null) Switch(ref flame.PouchOn, flame.PouchParticle, false);
            flame.PouchParticle = null;
            flame.PouchCarrier = null;
            string where = null;
            try
            {
                GameEntity weapon = weak.IsValid ? GameEntity.CreateFromWeakEntity(weak) : null;
                GameEntity sling = FindSlingSkeleton(agent, weapon);
                Skeleton skeleton = sling?.Skeleton;
                float reach = 0f;
                sbyte pouch = skeleton != null ? Pouch(skeleton, out reach) : (sbyte)-1;
                if (pouch >= 0)
                {
                    GameEntity carrier = GameEntity.CreateEmpty(Mission.Scene, true, true, true);
                    MatrixFrame frame = MatrixFrame.Identity;
                    ParticleSystem particle = ParticleSystem.CreateParticleSystemAttachedToEntity(Flame, carrier, ref frame);
                    if (particle != null)
                    {
                        sling.AddChild(carrier);
                        skeleton.AddComponentToBone(pouch, particle);
                        particle.SetEnable(false);
                        flame.PouchCarrier = carrier;
                        flame.PouchParticle = particle;
                        flame.JustMade = true;
                        where = $"the sling's bone {skeleton.GetBoneName(pouch)}, {reach:0.00} m from its root now";
                    }
                    else carrier.Remove(0);
                }
                if (!_slingLogged && (where != null || flame.PouchTries >= PouchTries))
                {
                    _slingLogged = true;
                    SotorLog.Info(where != null ? $"Fire Balls: {agent.Name}'s loaded sling burns, on {where} (try {flame.PouchTries})."
                        : $"Fire Balls: no flame on {agent.Name}'s sling (no sling skeleton found in {PouchTries} tries).");
                }
            }
            catch (Exception ex)
            {
                Warn($"the flame on {agent.Name}'s sling failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const int SearchMost = 64, WeaponBonesMost = 16;

        private GameEntity FindSlingSkeleton(Agent agent, GameEntity weapon)
        {
            var queue = new Queue<GameEntity>();
            var seen = new List<string>();
            if (weapon != null) queue.Enqueue(weapon);
            GameEntity body = agent.AgentVisuals?.GetEntity();
            if (body != null)
                for (int i = 0; i < body.ChildCount; i++) queue.Enqueue(body.GetChild(i));
            GameEntity found = null;
            for (int looked = 0; queue.Count > 0 && looked < SearchMost && found == null; looked++)
            {
                GameEntity entity = queue.Dequeue();
                if (entity == null) continue;
                Skeleton skeleton = entity.Skeleton;
                int bones = skeleton != null && skeleton.IsValid ? skeleton.GetBoneCount() : 0;
                string first = bones > 0 ? skeleton.GetBoneName(0) : "-";
                seen.Add($"{entity.Name}: {bones} bone(s), {first}");
                if (bones >= 2 && bones <= WeaponBonesMost && first.IndexOf("holster", StringComparison.OrdinalIgnoreCase) < 0)
                    found = entity;
                for (int i = 0; i < entity.ChildCount; i++) queue.Enqueue(entity.GetChild(i));
            }
            if (!_slingLogged) SotorLog.Info($"Fire Balls: looking for the sling's skeleton: {string.Join("; ", seen)}.");
            return found;
        }

        private sbyte Pouch(Skeleton skeleton, out float reach)
        {
            sbyte count = skeleton.GetBoneCount();
            Vec3 root = skeleton.GetBoneEntitialFrame(0).origin;
            var bones = new List<string>();
            for (sbyte b = 1; b < count; b++)
                bones.Add($"{skeleton.GetBoneName(b)} {skeleton.GetBoneEntitialFrame(b).origin.Distance(root):0.00} m");
            sbyte last = (sbyte)(count - 1);
            reach = skeleton.GetBoneEntitialFrame(last).origin.Distance(root);
            if (!_slingLogged)
                SotorLog.Info($"Fire Balls: the sling's bones from its root now: {string.Join(", ", bones)}; the flame on {skeleton.GetBoneName(last)}.");
            return last;
        }

        public override void OnAgentShootMissile(Agent shooterAgent, EquipmentIndex weaponIndex, Vec3 position, Vec3 velocity,
            Mat3 orientation, bool hasRigidBody, int forcedMissileIndex)
        {
            if (shooterAgent == null || !_hands.ContainsKey(shooterAgent) && !Carries(shooterAgent)) return;
            try
            {

                if (_slings.TryGetValue(shooterAgent, out SlingFlame sling))
                {
                    sling.Thrown = true;
                    Switch(ref sling.PouchOn, sling.PouchParticle, false);
                    Switch(ref sling.HandOn, sling.HandParticle, false);
                }
                Mission.Missile missile = null;
                foreach (Mission.Missile m in Mission.MissilesList)
                    if (m.ShooterAgent == shooterAgent && !_flying.Contains(m) && SotorFireBallsItem.Is(m.Weapon)) missile = m;
                if (missile?.Entity == null) return;
                missile.Entity.AddParticleSystemComponent(Flame);
                _flying.Add(missile);
                if (_flightLogged) return;
                _flightLogged = true;
                SotorLog.Info($"Fire Balls: {shooterAgent.Name}'s stone burns in flight.");
            }
            catch (Exception ex)
            {
                Warn($"the flame on a thrown stone failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissileHit(Agent attacker, Agent victim, bool isCanceled, AttackCollisionData collisionData)
        {
            if (!collisionData.IsMissile || _flying.Count == 0) return;
            try
            {
                foreach (Mission.Missile missile in _flying)
                {
                    if (missile.Index != collisionData.AffectorWeaponSlotOrMissileIndex) continue;
                    missile.Entity?.RemoveAllParticleSystems();
                    _flying.Remove(missile);
                    break;
                }
            }
            catch (Exception ex)
            {
                Warn($"putting a landed stone out failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            if (affectedAgent != null && _slings.TryGetValue(affectedAgent, out SlingFlame sling))
            {

                _slings.Remove(affectedAgent);
                try
                {
                    if (affectedAgent.AgentVisuals != null && affectedAgent.AgentVisuals.IsValid())
                    {
                        Switch(ref sling.PouchOn, sling.PouchParticle, false);
                        Switch(ref sling.HandOn, sling.HandParticle, false);
                    }
                }
                catch { }
            }
            if (affectedAgent == null || !_hands.TryGetValue(affectedAgent, out HandFlame hand)) return;
            _hands.Remove(affectedAgent);
            try
            {
                hand.Particle?.SetEnable(false);

                if (hand.Carrier != null && affectedAgent.AgentVisuals != null && affectedAgent.AgentVisuals.IsValid())
                {
                    hand.Carrier.RemoveAllParticleSystems();
                    affectedAgent.AgentVisuals.RemoveChildEntity(hand.Carrier, 0);
                }
            }
            catch { }
        }

        protected override void OnEndMission()
        {
            _hands.Clear();
            _slings.Clear();
            _slingers.Clear();
            _waiting.Clear();
            _flying.Clear();
            base.OnEndMission();
        }

        private void Warn(string what)
        {
            if (_warned) return;
            _warned = true;
            SotorLog.Warn("Fire Balls: " + what + ".");
        }
    }
}
