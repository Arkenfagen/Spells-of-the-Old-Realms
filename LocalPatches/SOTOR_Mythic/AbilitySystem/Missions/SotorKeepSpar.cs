using System;
using System.Collections.Generic;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorKeepSpar : MissionLogic
    {
        internal static SotorKeepSpar Current;

        private enum State { None, On, Over }
        private State _state;
        private bool _starting, _playerWon, _playerFell;
        private Agent _rowan;

        private SotorSparFury _fury;
        private float _timer;
        private readonly List<EquipmentIndex> _lent = new List<EquipmentIndex>();
        private readonly List<(Agent Agent, bool CouldAttack)> _standingBack = new List<(Agent, bool)>();
        private const float EndBeat = 2.2f;

        internal static bool JustEnded { get; set; }
        internal static bool PlayerWon { get; private set; }

        internal static bool BansMagic(Mission mission)
        {
            SotorKeepSpar me = Current;
            return me != null && mission != null && me.Mission == mission && (me._startAsked || me._starting || me._state != State.None);
        }

        public SotorKeepSpar()
        {
            Current = this;
            JustEnded = false;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            if (Current == this) Current = null;
        }

        private bool _startAsked;

        internal static void Start()
        {
            if (Current != null) Current._startAsked = true;
        }

        private void Begin()
        {
            Agent main = Agent.Main;
            Agent walking = SotorBloodKeepMission.RowanAgent;
            if (_state != State.None || main == null || !main.IsActive() || walking == null || !walking.IsActive()) return;
            CharacterObject rowan = walking.Character as CharacterObject;
            if (rowan == null) return;
            _starting = true;

            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            Team theirs = Mission.Teams.Attacker ?? Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF4A0E0Eu, 0xFF1A1A1Au, null, true, false, true);

            try { theirs.SetIsEnemyOf(Mission.PlayerTeam, true); Mission.PlayerTeam.SetIsEnemyOf(theirs, true); } catch { }

            Vec3 at = walking.Position;
            Vec2 toPlayer = main.Position.AsVec2 - at.AsVec2;
            Vec2 face = toPlayer.LengthSquared > 0.01f ? toPlayer.Normalized() : Vec2.Forward;
            SotorBloodKeepMission.Current?.RowanToSpar();
            try { walking.FadeOut(true, false); } catch { }

            Formation formation = theirs.GetFormation(FormationClass.Infantry);
            formation.BeginSpawn(1, false);
            if (rowan.IsHero) SotorVampireHouse.FullHealth(rowan.HeroObject);
            _rowan = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(rowan))
                .Team(theirs)
                .Formation(formation)
                .InitialPosition(at + new Vec3(0f, 0f, 0.2f))
                .InitialDirection(face)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI));
            formation.EndSpawn();
            if (_rowan == null) { _starting = false; return; }
            _rowan.Health = _rowan.HealthLimit;
            _rowan.SetWatchState(Agent.WatchState.Alarmed);
            formation.SetMovementOrder(MovementOrder.MovementOrderCharge);

            _rowan.SetAutomaticTargetSelection(false);
            _rowan.SetTargetAgent(main);
            _rowan.SetMortalityState(Agent.MortalityState.Mortal);
            main.SetMortalityState(Agent.MortalityState.Mortal);
            _playerFell = false;
            StandBack(true);
            LendWeapons(main);
            _fury = SotorSparFury.Give(_rowan, main, "the Blood Keep");
            _state = State.On;
            _starting = false;
            SotorLog.Info($"Blood Keep: Rowan's spar begins (his health {_rowan.HealthLimit:0}, yours {main.Health:0}/{main.HealthLimit:0}).");
        }

        private void StandBack(bool on)
        {
            if (on)
            {
                _standingBack.Clear();
                foreach (Agent a in Mission.Agents)
                {
                    if (a == null || !a.IsActive() || !a.IsHuman || a == Agent.Main || a == _rowan) continue;
                    try
                    {
                        bool could = a.GetAgentFlags().HasAnyFlag(AgentFlag.CanAttack);
                        _standingBack.Add((a, could));
                        a.SetMortalityState(Agent.MortalityState.Invulnerable);
                        if (could) a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                    }
                    catch { }
                }
                return;
            }
            foreach (var (a, could) in _standingBack)
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    if (could) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetWatchState(Agent.WatchState.Patrolling);
                }
                catch { }
            }
            _standingBack.Clear();
        }

        private void LendWeapons(Agent main)
        {
            _lent.Clear();
            Equipment battle = Hero.MainHero?.BattleEquipment;
            if (battle == null) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                if (!main.Equipment[s].IsEmpty) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
            {
                EquipmentElement e = battle[s];
                if (e.IsEmpty || e.Item == null) continue;
                var weapon = new MissionWeapon(e.Item, e.ItemModifier, Hero.MainHero.ClanBanner);
                main.EquipWeaponWithNewEntity(s, ref weapon);
                _lent.Add(s);
            }
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (_state != State.On || affectedAgent == null || affectorAgent == null || affectorAgent == affectedAgent) return;
            if (affectedAgent != Agent.Main && affectedAgent != _rowan) return;

            if (affectorAgent != Agent.Main && affectorAgent != _rowan)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                return;
            }
            if (affectorAgent == Agent.Main) SotorVampireHouse.GiveHitXp(affectorAgent, affectedAgent, affectorWeapon.CurrentUsageItem, blow.MovementSpeedDamageModifier, blow.InflictedDamage);
            bool knockedOut = affectedAgent.Health < 1f;
            if (knockedOut) affectedAgent.Health = 1f;
            bool knockedDown = blow.BlowFlag.HasAnyFlag(BlowFlags.KnockDown);
            if (!knockedOut && !knockedDown) return;
            _playerWon = affectedAgent == _rowan;
            _playerFell = knockedOut && !_playerWon;
            _state = State.Over;
            _timer = 0f;
            _fury?.End();
            SotorBloodPath.Add(SotorBloodPath.KSparred, 1);
            foreach (Agent a in new[] { Agent.Main, _rowan })
                if (a != null && a.IsActive()) a.SetMortalityState(Agent.MortalityState.Immortal);
            if (knockedOut) PlayAct(affectedAgent, "act_death_fall_back_heavy");
            try { _rowan?.Formation?.SetMovementOrder(MovementOrder.MovementOrderStop); } catch { }
            SotorLog.Info($"Blood Keep: the spar is over; the player {(_playerWon ? "WON" : "LOST")} ({(knockedOut ? "knocked out" : "a knockdown")}).");
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_startAsked && Campaign.Current?.ConversationManager?.IsConversationInProgress != true)
            {
                _startAsked = false;
                Try("Rowan's spar", Begin);
            }
            if (_state == State.None) return;
            try
            {
                if (_state == State.On && _rowan != null && _rowan.IsActive() && Agent.Main != null && Agent.Main.IsActive()
                    && _rowan.GetTargetAgent() != Agent.Main)
                    _rowan.SetTargetAgent(Agent.Main);
                if (_state == State.On) _fury?.Tick(Mission);
                if (_state != State.Over) return;
                _timer += dt;
                if (_timer < EndBeat) return;
                End();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the spar's tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void End()
        {
            _state = State.None;
            Agent main = Agent.Main;
            CharacterObject rowan = _rowan?.Character as CharacterObject;
            Vec3 at = _rowan != null && _rowan.IsActive() ? _rowan.Position : main?.Position ?? Vec3.Zero;
            _fury?.End();
            _fury = null;
            if (_rowan != null && _rowan.IsActive()) try { _rowan.FadeOut(true, false); } catch { }
            _rowan = null;
            if (main != null && main.IsActive())
            {
                main.Health = main.HealthLimit;
                main.SetMortalityState(Agent.MortalityState.Mortal);
                foreach (EquipmentIndex s in _lent)
                    try { main.RemoveEquippedWeapon(s); } catch { }
                try { main.SetWatchState(Agent.WatchState.Patrolling); } catch { }

                if (_playerFell) PlayAct(main, "act_stand_up_floor_1");
            }
            _lent.Clear();
            _playerFell = false;
            try { if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints; } catch { }
            SotorVampireHouse.GiveSparRelation(_playerWon);
            StandBack(false);
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            PlayerWon = _playerWon;
            JustEnded = true;
            SotorBloodKeepMission.Current?.RowanAfterSpar(at);
            SotorLog.Info("Blood Keep: both healed after the spar.");
        }

        private static void PlayAct(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try { agent.SetActionChannel(0, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); }
            catch { }
        }

        private void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                _starting = false;
                SotorLog.Warn($"Blood Keep: {what} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
