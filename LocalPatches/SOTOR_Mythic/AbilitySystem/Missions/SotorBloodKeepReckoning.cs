using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Conversation.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public partial class SotorBloodKeepMission
    {
        internal enum Reckon { None, Fighting, Down, LastWords, Executing, AfterTalk }
        private Reckon _reckon;
        private SotorExecution _rkExecution;
        internal static Reckon ReckonBeat => Current?._reckon ?? Reckon.None;

        private Team _rkTeam;
        private Agent _rkDown;
        private float _rkTimer;
        private bool _rkYield, _rkStaged, _rkElderTalked;
        private readonly List<Agent> _rkStepOut = new List<Agent>();
        private readonly List<(Agent Agent, bool CouldAttack, Team Team)> _rkStandingBack = new List<(Agent, bool, Team)>();
        private readonly List<EquipmentIndex> _rkLent = new List<EquipmentIndex>();
        private const float RkHerHealth = 2.5f, RkHalderHealth = 2f, RkYields = 0.12f;

        private bool _reckoningAsked;

        internal static void StartReckoning()
        {
            SotorBloodKeepMission me = Current;
            if (me != null) me._reckoningAsked = true;
        }

        private void BeginReckoning()
        {

            if (SotorBloodPath.Flag(CampaignBehaviors.SotorBloodEnd.KAgainstElder)) { BeginRebel(); return; }
            if (_reckon != Reckon.None || Mode == Visit.Fight) return;
            Agent main = _player != null && _player.IsActive() ? _player : Agent.Main;
            if (main == null || _countess == null || !_countess.IsActive())
            {
                SotorLog.Warn("Blood Keep: the reckoning cannot start (no Countess in the hall).");
                return;
            }
            _kfDeadAt = -1f;
            _rkElderTalked = false;

            SotorCountessMist.ResetUses();
            _rkStepOut.Clear();
            _rkStageDone = false;

            KfSnapshot();

            _throneSeat = null;
            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            Team ours = Mission.PlayerTeam;
            _rkTeam = Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2B1A3Au, 0xFF0A0A0Au);
            _rkTeam.SetIsEnemyOf(ours, true);
            ours.SetIsEnemyOf(_rkTeam, true);

            Formation hers = _rkTeam.GetFormation(FormationClass.Infantry);
            _countess = Rearm(_countess, Character(CampaignBehaviors.SotorMentorHeroes.CountessId), _rkTeam, hers, main.Position);
            if (_countess != null)
            {
                ArmCountess(_countess);
                Toughen(_countess, RkHerHealth);
            }
            if (_halder != null && _halder.IsActive() && SotorBloodKeep.HalderTurned)
            {
                _halder = Rearm(_halder, HalderCharacter(), _rkTeam, hers, main.Position);
                if (_halder != null) Toughen(_halder, RkHalderHealth);
            }
            else _halder = null;

            Formation formation = ours.GetFormation(FormationClass.Infantry);
            if (_elder != null && _elder.IsActive())
            {
                try { if (_elder.CurrentlyUsedGameObject != null) _elder.StopUsingGameObject(true); } catch { }
                _elder = Rearm(_elder, Character(CampaignBehaviors.SotorMentorDialogs.VampireId), ours, formation, _countess?.Position ?? main.Position);
                if (_elder != null) _elderFury = SotorElderFury.Empower(_elder, "the Countess's reckoning");
            }
            if (_rowan != null && _rowan.IsActive())
            {
                try
                {
                    _rowan.TeleportToPosition(FirstSpot(main.Position + new Vec3(1.2f, -1.2f, 0f), Toward(main.Position, _countess?.Position ?? main.Position)));
                    _rowan.Formation = formation;
                }
                catch { }
            }
            NoTalk(_elder);
            NoTalk(_rowan);
            NoTalk(_halder);

            KfGuardsJoin(ours, formation, main, _elder, _rowan, _countess, _halder);
            StandBack(true, main);
            LendWeapons(main);
            foreach (Agent a in new[] { main, _elder, _rowan, _countess, _halder })
                if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            try { main.SetMortalityState(Agent.MortalityState.Mortal); } catch { }
            hers?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            hers?.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
            formation?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            _reckon = Reckon.Fighting;
            _rkTimer = 0f;
            SotorBattleMusicView.Begin(150);
            SotorLog.Info($"Blood Keep: the reckoning: the Countess {(_countess != null ? $"armed ({_countess.HealthLimit:0} hp)" : "MISSING")}, Halder {(_halder != null ? "at her side" : "not here")}; "
                          + $"the Elder {(_elder != null ? "armed" : "MISSING")}, Rowan {(_rowan != null ? "at your side" : "not here")}; {_rkStandingBack.Count} stand back.");
        }

        private Agent Rearm(Agent old, CharacterObject who, Team team, Formation formation, Vec3 look)
        {
            if (who == null) return old;
            Vec3 at = old != null && old.IsActive() ? old.Position : look;

            if (old != null && old.IsActive() && old.CurrentlyUsedGameObject != null)
            {
                Vec2 d = Toward(at, look);
                at = FirstSpot(at + new Vec3(d.x * 0.9f, d.y * 0.9f, 0f), d);
            }

            try { if (old != null && old.IsActive() && old.CurrentlyUsedGameObject != null) old.StopUsingGameObject(true); } catch { }
            try { old?.FadeOut(true, false); } catch { }
            if (who.IsHero && who.HeroObject != null) SotorVampireHouse.FullHealth(who.HeroObject);

            _rearming = true;
            Agent a;
            try { a = Spawn(who, at, Toward(at, look), team, false, formation); }
            finally { _rearming = false; }
            if (a != null) a.Health = a.HealthLimit;
            return a;
        }

        private static void Toughen(Agent a, float factor)
        {
            if (a == null || !a.IsActive()) return;
            float hp = a.HealthLimit * factor;
            a.BaseHealthLimit = hp;
            a.HealthLimit = hp;
            a.Health = hp;
            a.SetMortalityState(Agent.MortalityState.Mortal);
            a.UpdateAgentProperties();
        }

        private void StandBack(bool on, Agent main)
        {
            if (on)
            {
                _rkStandingBack.Clear();

                KfTradesmenAway();
                var fighters = new HashSet<Agent> { main, _elder, _rowan, _countess, _halder };
                foreach (Agent a in Mission.Agents)
                {

                    if (a == null || !a.IsActive() || !a.IsHuman || fighters.Contains(a) || KfIsJoinedGuard(a)) continue;
                    if (a == _smith || a == _merchant || a == _steward || a.IsFadingOut()) continue;
                    try
                    {
                        bool could = a.GetAgentFlags().HasAnyFlag(AgentFlag.CanAttack);
                        Team was = a.Team;
                        _rkStandingBack.Add((a, could, was));
                        a.SetMortalityState(Agent.MortalityState.Invulnerable);
                        if (could) a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);

                        if (was != null)
                        {
                            if (a.Formation != null) a.Formation = null;
                            SOTOR.AbilitySystem.SotorAgentSide.Remember(a, was);
                            a.SetTeam(null, false);
                        }
                    }
                    catch { }
                }
                return;
            }
            foreach (var (a, could, was) in _rkStandingBack)
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    if (was != null && a.Team != was) a.SetTeam(was, true);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    if (could) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetWatchState(Agent.WatchState.Patrolling);
                }
                catch { }
            }
            _rkStandingBack.Clear();
        }

        private void LendWeapons(Agent main)
        {
            _rkLent.Clear();
            Equipment battle = Hero.MainHero?.BattleEquipment;
            if (battle == null || main == null) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                if (!main.Equipment[s].IsEmpty) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
            {
                EquipmentElement e = battle[s];
                if (e.IsEmpty || e.Item == null) continue;
                var weapon = new MissionWeapon(e.Item, e.ItemModifier, Hero.MainHero.ClanBanner);
                main.EquipWeaponWithNewEntity(s, ref weapon);
                _rkLent.Add(s);
            }
        }

        private void ReckonHit(Agent hit)
        {
            if (_reckon == Reckon.None || hit == null) return;
            Agent main = _player != null && _player.IsActive() ? _player : Agent.Main;

            if (hit != main && hit.Health < 1f && (hit == _elder || hit == _rowan || hit == _countess)) hit.Health = 1f;
            if (_reckon != Reckon.Fighting || hit == main) return;
            if (hit == _elder || hit == _rowan)
            {

                if (hit.Health < 1f) hit.Health = 1f;
                if (hit.Health <= 1.5f && !KfIsDown(hit) && !_rkStepOut.Contains(hit)) _rkStepOut.Add(hit);
                return;
            }
            if (hit == _countess)
            {

                if (SotorCountessMist.Handled(hit, hit.HealthLimit * RkYields)) return;
                if (hit.Health < 1f) hit.Health = 1f;
                if (hit.Health <= Math.Max(1.5f, hit.HealthLimit * RkYields)) _rkYield = true;
                return;
            }

        }

        private void RkHalderRemoved(Agent a)
        {
            if (_reckon == Reckon.None || a == null || a != _halder) return;
            RkHalderDies();
        }

        private bool TickReckoning(float dt)
        {
            if (_reckon == Reckon.None) return false;
            _rkTimer += dt;
            try
            {
                if (_reckon == Reckon.Fighting)
                {
                    _elderFury?.Tick(Mission);
                    KfTickDowns(Mission.PlayerTeam?.GetFormation(FormationClass.Infantry));
                }
                KfTickOuts();
                foreach (Agent a in _rkStepOut) RkStepOut(a);
                _rkStepOut.Clear();
                switch (_reckon)
                {
                    case Reckon.Fighting:
                        if (_countess == null || !_countess.IsActive()) { _countess = null; RkDefeated(); return true; }
                        if (_rkYield || _countess.Health <= Math.Max(1.5f, _countess.HealthLimit * RkYields))
                        {
                            _rkYield = false;
                            if (!SotorCountessMist.Handled(_countess, _countess.HealthLimit * RkYields)) RkYield();
                        }
                        return true;
                    case Reckon.Down:
                        RkTickDown();
                        return true;
                    case Reckon.LastWords:
                        PlayWeary(_countess, false);
                        if (Talking) return true;

                        if (_halder != null && _halder.IsActive()) RkHalderDies();
                        _reckon = Reckon.Executing;
                        _rkTimer = 0f;
                        _rkExecution = SotorExecution.Begin(_elder, _countess, () =>
                        {
                            _countess = null;
                            _rkExecution = null;
                            _reckon = Reckon.AfterTalk;
                            _rkTimer = 0f;
                        }, "Blood Keep reckoning");
                        return true;
                    case Reckon.Executing:
                        PlayWeary(_countess, false);
                        _rkExecution?.Tick(dt);
                        return true;
                    case Reckon.AfterTalk:
                        if (_rkTimer < 1.5f || Talking) return true;
                        if (!_rkElderTalked && _elder != null && _elder.IsActive())
                        {
                            _rkElderTalked = true;
                            _rkTimer = 0.6f;
                            Agent main = _player ?? Agent.Main;

                            if (main != null)
                            {
                                Vec2 d = (main.Position - _elder.Position).AsVec2;
                                if (d.LengthSquared > 0.01f) { d = d.Normalized(); _elder.LookDirection = new Vec3(d.x, d.y, 0f); _elder.SetMovementDirection(in d); }
                            }
                            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                            if (talk != null) Uninteractable(talk).Remove(_elder);
                            Talk(_elder, "the Elder after the Countess");
                            return true;
                        }
                        RkDone();
                        return false;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the reckoning's tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
            return _reckon != Reckon.None;
        }

        private void RkStepOut(Agent a)
        {
            if (a == null || !a.IsActive() || KfIsDown(a)) return;
            KfDown(a);
        }

        private void RkWhole()
        {
            KfUpAll();
            foreach (Agent a in new[] { _elder, _rowan })
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    a.Health = a.HealthLimit;
                    a.SetWatchState(Agent.WatchState.Patrolling);
                }
                catch { }
            }
        }

        private void RkPeace()
        {
            Team ours = Mission.PlayerTeam;
            if (_rkTeam != null && ours != null)
            {
                try { _rkTeam.SetIsEnemyOf(ours, false); ours.SetIsEnemyOf(_rkTeam, false); } catch { }
            }
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            ours?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
        }

        private void RkHalderDies()
        {
            if (_halder == null) return;
            _halder = null;
            CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
            SotorLog.Info("Blood Keep: Halder falls in the reckoning.");
        }

        private void RkYield()
        {
            if (_countess == null || !_countess.IsActive()) return;
            SotorBattleMusicView.End();
            _reckon = Reckon.Down;
            _rkTimer = 0f;
            _rkStaged = false;
            _rkStageDone = false;
            RkPeace();

            KfKnockOut(_countess);

            if (_halder != null && _halder.IsActive()) KfKnockOut(_halder);
            _rkDown = _countess;

            KfClearRaised(_countess, _halder, _elder, _rowan);
            RkWhole();
            SotorLog.Info("Blood Keep: the Countess is beaten down in the reckoning.");
        }

        private bool _rkStageDone;

        private void RkTickDown()
        {
            if (!_rkStaged)
            {
                if (_rkTimer < 2.2f || _fade != 0) return;
                _rkStaged = true;
                FadeThrough(RkStageLastWords, () => { _rkTimer = 0f; _rkStageDone = true; });
                return;
            }
            if (!_rkStageDone) return;
            PlayWeary(_countess, false);
            if (_rkTimer < 0.9f || Talking) return;
            _reckon = Reckon.LastWords;
            Talk(_countess, "the Countess's last words");
        }

        private void RkStageLastWords()
        {
            KfClearEffects();
            if (_halder != null && _halder.IsActive()) { RkKill(_halder); RkHalderDies(); }
            Agent fallen = _rkDown ?? _countess;
            _rkDown = null;
            KfClearRaised(fallen, _elder, _rowan);
            KfClearFloor();
            KfUpAll();
            KfGuardsFresh();
            _countess = KfStandBeforeThrone(fallen, Character(CampaignBehaviors.SotorMentorHeroes.CountessId), _rkTeam);
            KfPlaceYou();
            Place(_elder, FateElder, HalderSpot);
            Place(_rowan, FateRowan, HalderSpot);
            SotorLog.Info($"Blood Keep: her last words staged in the throne room (the Countess {(_countess != null ? "before the throne" : "MISSING")}).");
        }

        private void RkDefeated()
        {
            SotorBattleMusicView.End();
            KfClearEffects();
            if (_halder != null && _halder.IsActive()) RkHalderDies();
            foreach (Agent a in _rkTeam?.ActiveAgents.ToList() ?? new List<Agent>())
                try { a.FadeOut(true, false); } catch { }
            KfClearRaised(_elder, _rowan);
            RkPeace();
            RkWhole();
            _reckon = Reckon.AfterTalk;
            _rkTimer = 0f;
        }

        private void RkDone()
        {
            _reckon = Reckon.None;
            KfClearEffects();

            Action reset = () => { KfClearRaised(_elder, _rowan); KfClearFloor(); KfGuardsFresh(); KfTradesmenBack(); RkRemakeHall(); };
            if (_fade == 0) FadeThrough(reset, null);
            else reset();
            RkRestore();
            SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 2);
            SotorBloodPath.Set(SotorBloodPath.KSchism, SotorBloodPath.SchismElder);
            SotorBloodPath.Set(CampaignBehaviors.SotorBloodEnd.KExiled, 0);
            SotorBloodPath.SetStep(SotorBloodPath.CountessReturned);
            SotorBloodPath.WaitUntilWitchingHour();
            SotorBloodPath.SetFlag(CampaignBehaviors.SotorBloodEnd.KWitchingNoticed, false);
            SotorBloodPathFlow.Notice("sotor_vp2_cr_done");
            SotorLog.Info("Blood Keep: the reckoning is over; the Countess is dead; a day until the Elder's challenge.");
        }

        private void RkRemakeHall()
        {
            Team home = Mission.PlayerTeam;
            if (_elder != null)
            {
                try { if (_elder.CurrentlyUsedGameObject != null) _elder.StopUsingGameObject(true); } catch { }
                try { _elder.FadeOut(true, false); } catch { }
                _elder = null;
            }
            _throneSeat = FindThroneSeat();
            CharacterObject elder = Character(CampaignBehaviors.SotorMentorDialogs.VampireId);
            if (_throneSeat != null)
            {
                MatrixFrame f = _throneSeat.GameEntity.GetGlobalFrame();
                _elder = Spawn(elder, f.origin, f.rotation.f.AsVec2, home, KeepCivilian);
                Seat(_elder, _throneSeat);
            }
            else _elder = Spawn(elder, ElderStand, Toward(ElderStand, HallPlayer), home, KeepCivilian);
            if (_rowan != null)
            {
                try { _rowan.FadeOut(true, false); } catch { }
                _rowan = null;
            }
            _rowanHomeAfterTalk = false;
            PlaceRowan(home, _rowanHome, _rowanFace);
            SotorLog.Info($"Blood Keep: the hall made again after the reckoning (the Elder {(_throneSeat != null ? "on his throne" : "before it")}, Rowan {(_rowan != null ? "at his dummy" : "not here")}).");
        }

        private void RkRestore()
        {
            Agent main = _player ?? Agent.Main;
            StandBack(false, main);
            if (main != null && main.IsActive())
            {
                foreach (EquipmentIndex s in _rkLent)
                    try { main.RemoveEquippedWeapon(s); } catch { }
                try
                {
                    main.Health = main.HealthLimit;
                    main.SetWatchState(Agent.WatchState.Patrolling);
                }
                catch { }
            }
            _rkLent.Clear();

            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk != null)
                foreach (Agent a in new[] { _elder, _rowan })
                    if (a != null) Uninteractable(talk).Remove(a);
            try { if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints; } catch { }
            _elderFury = null;
            if (Mission.Mode != MissionMode.StartUp) Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
        }

        private void RkKill(Agent a, Agent by = null)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Mortal);
                int owner = by != null && by.IsActive() ? by.Index : _player != null ? _player.Index : a.Index;
                var blow = new Blow(owner)
                {
                    DamageType = DamageTypes.Cut,
                    BaseMagnitude = 10000f,
                    GlobalPosition = a.Position,
                    DamagedPercentage = 1f,
                };
                a.Die(blow, Agent.KillInfo.Invalid);
            }
            catch
            {
                try { a.FadeOut(true, false); } catch { }
            }
        }
    }
}
