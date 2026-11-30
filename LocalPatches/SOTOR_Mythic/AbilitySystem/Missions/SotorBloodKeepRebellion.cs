using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Conversation.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public partial class SotorBloodKeepMission
    {
        internal enum Rebel
        {
            None, Fighting, RowanDown, RowanFate, ElderDown, ElderFate, AfterElder, OfferTalk, CountessFight, CountessDown, CountessFate,
            HalderRelease, AscTalk,
        }
        private Rebel _rebel;
        internal static Rebel RebelBeat => Current?._rebel ?? Rebel.None;

        private Team _rbTeam;
        private Agent _rbDown, _rbYield, _rbHalderFoe;
        private float _rbTimer;
        private bool _rbStaged, _rbHalderOut, _rbHalderTalked, _rbAscCountessDone;
        private int _rbRowanChoice, _rbElderChoice, _rbCountessChoice, _rbCountessFateChoice, _rbHalderChoice;
        private readonly HashSet<Agent> _rbOut = new HashSet<Agent>();

        private readonly List<Agent> _rbStepOuts = new List<Agent>();
        private const float RbElderHealth = 3f, RbRowanHealth = 1.5f, RbHerHealth = 2.5f, RbHalderHealth = 2f, RbYields = 0.15f;

        internal static void ChooseRowan(int c) { if (Current != null) Current._rbRowanChoice = c; }

        internal static void ChooseElder(int c)
        {
            if (Current == null) return;
            Current._rbElderChoice = c;
            if (c == 1 || c == 2) try { SotorDarkRite.PlayFeedSound(); } catch { }
        }
        internal static void ChooseCountess(int c) { if (Current != null) Current._rbCountessChoice = c; }
        internal static void ChooseCountessFate(int c) { if (Current != null) Current._rbCountessFateChoice = c; }
        internal static void ChooseHalder(int c) { if (Current != null) Current._rbHalderChoice = c; }

        private static bool RowanFights(Agent rowan) => rowan != null && rowan.IsActive() && SotorBloodKeep.RowanJoined;

        private void BeginRebel()
        {
            if (_rebel != Rebel.None || Mode == Visit.Fight) return;
            Agent main = _player != null && _player.IsActive() ? _player : Agent.Main;
            if (main == null || _elder == null || !_elder.IsActive())
            {
                SotorLog.Warn("Blood Keep: Against the Elder cannot start (no Elder in the hall).");
                return;
            }
            _kfDeadAt = -1f;
            _rbYield = null;

            SotorCountessMist.ResetUses();
            _rbOut.Clear();
            _rbStepOuts.Clear();
            _rbRowanChoice = _rbElderChoice = _rbCountessChoice = _rbCountessFateChoice = _rbHalderChoice = 0;
            _rbHalderFoe = null;
            _rbHalderOut = _rbHalderTalked = _rbAscCountessDone = false;
            _rbStageDone = false;
            KfSnapshot();

            _throneSeat = null;
            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            Team ours = Mission.PlayerTeam;

            if (_rbTeam == null) _rbTeam = Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF5A0A0Au, 0xFF140404u);
            _rbTeam.SetIsEnemyOf(ours, true);
            ours.SetIsEnemyOf(_rbTeam, true);

            Formation theirs = _rbTeam.GetFormation(FormationClass.Infantry);
            _elder = Rearm(_elder, Character(CampaignBehaviors.SotorMentorDialogs.VampireId), _rbTeam, theirs, main.Position);
            if (_elder != null)
            {
                Toughen(_elder, RbElderHealth);

                _elderFury = SotorElderFury.Empower(_elder, "Against the Elder");
            }
            if (RowanFights(_rowan))
            {
                CharacterObject rowanChar = _rowan.Character as CharacterObject;
                _rowan = Rearm(_rowan, rowanChar, _rbTeam, theirs, main.Position);
                if (_rowan != null)
                {
                    Toughen(_rowan, RbRowanHealth);

                    Vec3 by = _elder != null && _elder.IsActive() ? _elder.Position : main.Position;
                    Vec2 face = Toward(by, main.Position);
                    try { _rowan.TeleportToPosition(FirstSpot(by + new Vec3(-face.y * 1.3f, face.x * 1.3f, 0f), face)); } catch { }
                }
            }
            else _rowan = null;

            Formation formation = ours.GetFormation(FormationClass.Infantry);
            if (_countess != null && _countess.IsActive())
            {
                _countess = Rearm(_countess, Character(CampaignBehaviors.SotorMentorHeroes.CountessId), ours, formation, _elder?.Position ?? main.Position);
                if (_countess != null) ArmCountess(_countess);
            }
            if (_halder != null && _halder.IsActive() && SotorBloodKeep.HalderTurned)
                _halder = Rearm(_halder, HalderCharacter(), ours, formation, _elder?.Position ?? main.Position);
            else _halder = null;
            NoTalk(_elder);
            NoTalk(_rowan);
            NoTalk(_countess);
            NoTalk(_halder);

            KfGuardsJoin(_rbTeam, theirs, main, _elder, _rowan, _countess, _halder);
            StandBack(true, main);
            LendWeapons(main);
            foreach (Agent a in new[] { main, _elder, _rowan, _countess, _halder })
                if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            try { main.SetMortalityState(Agent.MortalityState.Mortal); } catch { }
            theirs?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            formation?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            _rebel = Rebel.Fighting;
            _rbTimer = 0f;
            SotorBattleMusicView.Begin(150);
            SotorLog.Info($"Blood Keep: Against the Elder: the Elder {(_elder != null ? $"armed ({_elder.HealthLimit:0} hp)" : "MISSING")}, Rowan {(_rowan != null ? "at his side" : "not here")}; "
                          + $"the Countess {(_countess != null ? "at yours" : "MISSING")}, Halder {(_halder != null ? "at yours" : "not here")}; {_rkStandingBack.Count} stand back.");
        }

        private void RebelHit(Agent hit)
        {
            Agent main = _player != null && _player.IsActive() ? _player : Agent.Main;
            bool herFight = _rebel == Rebel.CountessFight;

            if (hit != null && hit != main && hit.Health < 1f && (hit == _elder || hit == _countess || hit == _halder || hit == _rbHalderFoe))
                hit.Health = 1f;
            if (_rebel != Rebel.Fighting && !herFight) return;
            if (hit == main) return;
            if (!herFight)
            {

                if (hit == _countess && SotorCountessMist.Handled(hit)) return;
                if (hit == _countess || hit == _halder)
                {

                    if (hit.Health <= 1.5f && !KfIsDown(hit) && _rbOut.Add(hit)) _rbStepOuts.Add(hit);
                    return;
                }
                if (hit == _rowan) return;
                if (hit == _elder)
                {
                    if (hit.Health < 1f) hit.Health = 1f;
                    float floor = Math.Max(1.5f, hit.HealthLimit * RbYields);

                    if (RowanFights(_rowan)) { if (hit.Health <= floor) hit.Health = floor + 1f; return; }
                    if (hit.Health <= floor) _rbYield = hit;
                }
                return;
            }

            if (hit == _countess)
            {
                if (SotorCountessMist.Handled(hit, hit.HealthLimit * RbYields)) return;
                if (hit.Health < 1f) hit.Health = 1f;
                if (hit.Health <= Math.Max(1.5f, hit.HealthLimit * RbYields)) _rbYield = hit;
                return;
            }
            if (hit == _rbHalderFoe)
            {
                if (hit.Health < 1f) hit.Health = 1f;
                if (!_rbHalderOut && hit.Health <= Math.Max(1.5f, hit.HealthLimit * RbYields)) { _rbHalderOut = true; _rbStepOuts.Add(hit); }
            }
        }

        private void RbCheckYields()
        {
            if (_rbYield != null) return;
            if (_rebel == Rebel.Fighting)
            {
                if (!RowanFights(_rowan) && _elder != null && _elder.IsActive() && _elder.Health <= Math.Max(1.5f, _elder.HealthLimit * RbYields)) _rbYield = _elder;
            }
            else if (_rebel == Rebel.CountessFight && _countess != null && _countess.IsActive()
                     && _countess.Health <= Math.Max(1.5f, _countess.HealthLimit * RbYields)
                     && !SotorCountessMist.Handled(_countess, _countess.HealthLimit * RbYields)) _rbYield = _countess;

            if (_rebel == Rebel.CountessFight && !_rbHalderOut && _rbHalderFoe != null && _rbHalderFoe.IsActive()
                && _rbHalderFoe.Health <= Math.Max(1.5f, _rbHalderFoe.HealthLimit * RbYields))
            {
                _rbHalderOut = true;
                _rbStepOuts.Add(_rbHalderFoe);
            }
        }

        private void RbAlliesWhole()
        {
            KfUpAll();
            foreach (Agent a in new[] { _countess, _halder })
                if (a != null && a.IsActive()) try { a.Health = a.HealthLimit; } catch { }
            _rbOut.Clear();
        }

        private void RbHalderRemoved(Agent a)
        {
            if (_rebel == Rebel.None || a == null || (a != _halder && a != _rbHalderFoe)) return;
            if (a == _halder) _halder = null;
            if (a == _rbHalderFoe) _rbHalderFoe = null;
            Story.Forget(a);
            CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
            SotorBloodPath.Set(SotorBloodEnd.KHalderEnd, 1);
            SotorLog.Info("Blood Keep: Against the Elder: Halder is killed all the same; his end marked.");
        }

        private void RbUnaim()
        {
            foreach (Agent a in new[] { _elder, _rowan, _countess, _halder, _rbHalderFoe })
                if (a != null && a.IsActive()) try { a.SetAutomaticTargetSelection(true); } catch { }
        }

        private void RbStepOut(Agent a)
        {
            if (a == null || !a.IsActive()) return;

            if (_rebel == Rebel.Fighting && (a == _countess || a == _halder)) { KfDown(a); return; }

            KfKnockOut(a);
        }

        private bool TickRebel(float dt)
        {
            if (_rebel == Rebel.None) return false;
            _rbTimer += dt;
            try
            {
                if (_rebel == Rebel.Fighting)
                {
                    _elderFury?.Tick(Mission);

                    KfTickDowns(Mission.PlayerTeam?.GetFormation(FormationClass.Infantry));
                    _rbOut.RemoveWhere(a => a != null && a.IsActive() && (a == _countess || a == _halder) && !KfIsDown(a));
                }
                foreach (Agent a in _rbStepOuts) RbStepOut(a);
                _rbStepOuts.Clear();
                KfTickOuts();
                PlayWearyFor();
                RbCheckYields();
                switch (_rebel)
                {
                    case Rebel.Fighting:

                        if (_rowan != null && !_rowan.IsActive()) RbRowanDies();
                        if (_elder == null || !_elder.IsActive()) { RbElderSlain(); return true; }
                        if (_rbYield != null)
                        {
                            Agent y = _rbYield;
                            _rbYield = null;
                            if (y == _rowan) RbDown(_rowan, Rebel.RowanDown);
                            else if (y == _elder) RbDown(_elder, Rebel.ElderDown);
                        }
                        return true;
                    case Rebel.RowanDown:
                    case Rebel.ElderDown:
                    case Rebel.CountessDown:
                        RbTickDown();
                        return true;
                    case Rebel.RowanFate:
                        if (Talking) return true;
                        RbRowanEnds();
                        return true;
                    case Rebel.ElderFate:
                        if (Talking) return true;
                        RbElderEnds();
                        return true;
                    case Rebel.AfterElder:
                        if (_rbTimer < 1.2f || Talking) return true;

                        if (_countess == null || !_countess.IsActive())
                        {
                            if (_countess == null) _rbCountessChoice = 1;
                            else { _countess = null; SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 2); }
                            RbFinish();
                            return true;
                        }
                        _rebel = Rebel.OfferTalk;
                        _rbTimer = 0f;
                        CanTalkNow(_countess);
                        Talk(_countess, "her offer (Against the Elder)");
                        return true;
                    case Rebel.OfferTalk:
                        if (Talking) return true;
                        if (_rbCountessChoice == 0)
                        {

                            if (_rbTimer < 2.5f) return true;
                            SotorLog.Warn("Blood Keep: Against the Elder: her offer has no answer; taken as \"Together, then.\".");
                            _rbCountessChoice = 1;
                        }
                        if (_rbCountessChoice == 2) RbArmHer();
                        else RbFinish();
                        return true;
                    case Rebel.CountessFight:

                        if (_rbYield != null && _rbYield == _countess) { _rbYield = null; RbDown(_countess, Rebel.CountessDown); }
                        else if (_countess == null || !_countess.IsActive())
                        {

                            SotorBattleMusicView.End();
                            KfClearEffects();
                            _countess = null;
                            SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 2);
                            RbPeace();
                            if (_rbHalderFoe != null && !_rbHalderOut) { _rbHalderOut = true; RbStepOut(_rbHalderFoe); }
                            KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe);
                            RbReleaseHalder();
                        }
                        return true;
                    case Rebel.CountessFate:
                        if (Talking) return true;
                        if (_rbCountessFateChoice == 2) SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 3);
                        else
                        {
                            RkKill(_countess);
                            _countess = null;
                            SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 2);
                        }
                        RbReleaseHalder();
                        return true;
                    case Rebel.HalderRelease:
                        if (_rbTimer < 1.5f || Talking) return true;
                        if (!_rbHalderTalked) { _rbHalderTalked = true; CanTalkNow(_halder); Talk(_halder, "Halder's release (Against the Elder)"); return true; }
                        RbHalderEnds();
                        RbFinish();
                        return true;
                    case Rebel.AscTalk:
                        if (_rbTimer < 0.8f || Talking) return true;

                        _rbAscCountessDone = true;
                        RbDone();
                        return false;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: Against the Elder's tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
            return _rebel != Rebel.None;
        }

        private void RbElderSlain()
        {
            _elder = null;
            SotorBloodPath.Set(SotorBloodPath.KElderEnd, 1);
            if (_rowan != null && _rowan.IsActive()) { RkKill(_rowan); RbRowanDies(); }
            SotorBattleMusicView.End();
            RbAlliesWhole();
            RbPeace();
            RbUnaim();
            _rebel = Rebel.AfterElder;
            _rbTimer = -100f;
            Action stage = () =>
            {
                KfClearEffects();
                KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe);
                KfClearRaised(_countess, _halder);
                KfGuardsLeave(remove: true);
                KfClearFloor();
                KfUpAll();
                RbStageWatchers();
                KfPlaceYou();
                SotorLog.Info("Blood Keep: Against the Elder: the Elder slain outright; the hall staged for her offer.");
            };
            if (_fade == 0) FadeThrough(stage, () => { _rbTimer = 0f; });
            else { stage(); _rbTimer = 0f; }
        }

        private void RbStageWatchers()
        {
            _countess = RbFreshWatcher(_countess, Character(CampaignBehaviors.SotorMentorHeroes.CountessId), FateCountess);
            _halder = RbFreshWatcher(_halder, HalderCharacter(), FateHalder);
        }

        private Agent RbFreshWatcher(Agent old, CharacterObject who, Vec3 at)
        {
            if (old == null || !old.IsActive() || who == null) return old;
            KfStandUp(old, 1f);
            try { old.FadeOut(true, false); } catch { }
            Vec2 face = Toward(at, HalderSpot);
            Agent a = Spawn(who, FirstSpot(at, face), face, Mission.PlayerTeam, false);
            if (a == null) return null;
            a.SetMortalityState(Agent.MortalityState.Invulnerable);
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            NoTalk(a);
            return a;
        }

        private void PlayWearyFor()
        {
            if (_rebel == Rebel.RowanFate) PlayWeary(_rowan, false);
            else if (_rebel == Rebel.ElderFate) PlayWeary(_elder, false);
            else if (_rebel == Rebel.CountessFate) PlayWeary(_countess, false);
            else if (_rebel == Rebel.HalderRelease) PlayWeary(_halder, false);
        }

        private void CanTalkNow(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Remove(a);
        }

        private void RbDown(Agent who, Rebel down)
        {
            if (who == null || !who.IsActive()) return;
            SotorBattleMusicView.End();

            if (down == Rebel.ElderDown) RbAlliesWhole();
            _rebel = down;
            _rbTimer = 0f;
            _rbStaged = false;
            RbPeace();

            KfKnockOut(who);
            _rbDown = who;
            RbUnaim();
            if (down == Rebel.CountessDown)
            {

                if (_rbHalderFoe != null && !_rbHalderOut) { _rbHalderOut = true; RbStepOut(_rbHalderFoe); }
                KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe);
            }

            else if (down == Rebel.ElderDown) KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe);
            SotorLog.Info($"Blood Keep: Against the Elder: {who.Name} is beaten down.");
        }

        private bool _rbStageDone;

        private void RbTickDown()
        {
            if (!_rbStaged)
            {
                if (_rbTimer < 2.2f || _fade != 0) return;
                _rbStaged = true;
                if (_rebel == Rebel.RowanDown)
                {

                    _rbTimer = 0f;
                    _rowan = RbRestand(_rbDown);
                    _rbDown = null;
                    _rbStageDone = true;
                    return;
                }
                _rbStageDone = false;
                FadeThrough(RbStageFall, () => { _rbTimer = 0f; _rbStageDone = true; });
                return;
            }
            if (!_rbStageDone) return;
            PlayWearyFor();
            if (_rbTimer < 0.9f || Talking) return;
            if (_rebel == Rebel.RowanDown) { _rebel = Rebel.RowanFate; CanTalkNow(_rowan); Talk(_rowan, "Rowan's fall (Against the Elder)"); }
            else if (_rebel == Rebel.ElderDown) { _rebel = Rebel.ElderFate; CanTalkNow(_elder); Talk(_elder, "the Elder's fall (Against the Elder)"); }
            else { _rebel = Rebel.CountessFate; CanTalkNow(_countess); Talk(_countess, "the Countess's fall (Against the Elder)"); }
        }

        private void RbStageFall()
        {
            KfClearEffects();
            Agent fallen = _rbDown;
            _rbDown = null;
            bool elder = _rebel == Rebel.ElderDown;
            KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe);
            KfClearRaised(fallen, _elder, _countess, _halder, _rbHalderFoe);
            KfGuardsLeave(remove: true);
            KfClearFloor();
            KfUpAll();
            Team ours = Mission.PlayerTeam;
            if (elder)
            {
                _elder = KfStandBeforeThrone(fallen, Character(CampaignBehaviors.SotorMentorDialogs.VampireId), ours);

                RbStageWatchers();
            }
            else
            {
                _countess = KfStandBeforeThrone(fallen, Character(CampaignBehaviors.SotorMentorHeroes.CountessId), ours);

                if (!KfIsOut(_rbHalderFoe)) Place(_rbHalderFoe, FateHalder, HalderSpot);
                Place(_halder, FateHalder, HalderSpot);

                if (_elder != null)
                {
                    KfWakeOut(_elder);
                    try { if (_elder.IsActive()) _elder.FadeOut(true, false); } catch { }
                    _elder = null;
                }
            }
            KfPlaceYou();
            SotorLog.Info($"Blood Keep: Against the Elder: {(elder ? "his" : "her")} fall staged in the throne room.");
        }

        private void RbRowanDies()
        {
            _rowan = null;
            SotorBloodPath.Set(SotorBloodPath.KCourtyardRowan, 1);
            SotorBloodPath.SetFlag(SotorRowanGuard.KRowanMortal);
            try
            {
                Hero h = SotorBloodKeep.RowanHero;
                if (h != null && h.IsAlive) KillCharacterAction.ApplyByMurder(h, Hero.MainHero, false);
                SotorLog.Info($"Blood Keep: Against the Elder: Rowan falls and dies; his hero {(h == null ? "missing" : h.IsAlive ? "STILL ALIVE (a mod kept him)" : "dead")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: Rowan's hero could not be marked dead ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Agent RbRestand(Agent fallen, Vec3? stand = null)
        {
            if (fallen == null) return null;
            KfWakeOut(fallen);
            Agent main = _player ?? Agent.Main;
            Vec3 at = stand ?? (fallen.IsActive() ? fallen.Position : main?.Position ?? Library);
            CharacterObject who = fallen.Character as CharacterObject;
            try { fallen.FadeOut(true, false); } catch { }
            Vec2 face = main != null ? Toward(at, main.Position) : LibraryFacing;
            Agent a = Spawn(who, FirstSpot(at, face), face, Mission.PlayerTeam, false);
            if (a == null) return null;
            a.SetMortalityState(Agent.MortalityState.Invulnerable);
            a.Health = Math.Max(1f, a.HealthLimit * 0.1f);
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            NoTalk(a);
            PlayWeary(a, true);
            return a;
        }

        private void RbPeace()
        {
            Team ours = Mission.PlayerTeam;
            if (_rbTeam != null && ours != null)
            {
                try { _rbTeam.SetIsEnemyOf(ours, false); ours.SetIsEnemyOf(_rbTeam, false); } catch { }
            }
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            ours?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
            _rbTeam?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
        }

        private void RbWar()
        {
            Team ours = Mission.PlayerTeam;
            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            if (_rbTeam != null && ours != null)
            {
                try { _rbTeam.SetIsEnemyOf(ours, true); ours.SetIsEnemyOf(_rbTeam, true); } catch { }
            }
            _rbTeam?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            ours?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderCharge);
        }

        private void RbRowanEnds()
        {
            Agent r = _rowan;
            _rowan = null;
            int choice = _rbRowanChoice == 0 ? 1 : _rbRowanChoice;
            if (r != null && r.IsActive())
            {
                if (choice == 2) PlayAct(r, "act_death_fall_back_heavy");
                RkKill(r);
            }
            SotorBloodPath.Set(SotorBloodPath.KCourtyardRowan, choice);
            SotorBloodPath.SetFlag(SotorRowanGuard.KRowanMortal);
            try
            {
                Hero h = SotorBloodKeep.RowanHero;
                if (h != null && h.IsAlive) KillCharacterAction.ApplyByMurder(h, Hero.MainHero, false);
                SotorLog.Info($"Blood Keep: Against the Elder: Rowan {(choice == 2 ? "bled out" : "was killed")}; his hero {(h == null ? "missing" : h.IsAlive ? "STILL ALIVE (a mod kept him)" : "dead")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: Rowan's hero could not be marked dead ({ex.GetType().Name}): {ex.Message}");
            }

            if (_elder != null && _elder.IsActive())
            {
                try { _elder.SetMortalityState(Agent.MortalityState.Mortal); _elder.SetWatchState(Agent.WatchState.Alarmed); } catch { }
                RbWar();
                _rebel = Rebel.Fighting;
                _rbTimer = 0f;
            }
            else RbElderSlain();
        }

        private void RbElderEnds()
        {
            int choice = _rbElderChoice == 0 ? 1 : _rbElderChoice;
            SotorBloodPath.Set(SotorBloodPath.KElderEnd, choice);

            if (choice == 1)
            {
                RkKill(_elder);
                _elder = null;
                _rebel = Rebel.AfterElder;
                _rbTimer = 0f;
            }
            else
            {

                KfKnockOut(_elder);
                _rebel = Rebel.OfferTalk;
                _rbTimer = 0f;
            }
            SotorLog.Info($"Blood Keep: Against the Elder: the Elder {(choice == 1 ? "is drunk dry" : "is her puppet")}.");
        }

        private void RbArmHer()
        {
            if (_countess == null || !_countess.IsActive()) { RbFinish(); return; }
            Agent main = _player ?? Agent.Main;
            Mission.SetMissionMode(MissionMode.Battle, false);

            KfKnockOut(_elder);

            KfSnapshot();
            Formation hers = _rbTeam.GetFormation(FormationClass.Infantry);
            _countess = Rearm(_countess, Character(CampaignBehaviors.SotorMentorHeroes.CountessId), _rbTeam, hers, main?.Position ?? Library);
            if (_countess != null)
            {

                if (main != null)
                {
                    Vec2 f = Toward(_countess.Position, main.Position);
                    try { _countess.TeleportToPosition(FirstSpot(_countess.Position - new Vec3(f.x * 3f, f.y * 3f, 0f), f)); } catch { }
                }
                ArmCountess(_countess);
                Toughen(_countess, RbHerHealth);
                NoTalk(_countess);
            }
            SotorCountessMist.ResetUses();
            if (_halder != null && _halder.IsActive())
            {
                _rbHalderFoe = Rearm(_halder, HalderCharacter(), _rbTeam, hers, main?.Position ?? Library);
                _halder = null;
                if (_rbHalderFoe != null) { Toughen(_rbHalderFoe, RbHalderHealth); NoTalk(_rbHalderFoe); }
                _rbHalderOut = false;
            }
            RbWar();
            foreach (Agent a in new[] { main, _countess, _rbHalderFoe })
                if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            _rbYield = null;
            _rebel = Rebel.CountessFight;
            _rbTimer = 0f;
            SotorBattleMusicView.Begin(150);
            SotorLog.Info($"Blood Keep: Against the Elder: her fight ({_countess?.HealthLimit ?? 0:0} hp), Halder {(_rbHalderFoe != null ? "at her side" : "not here")}.");
        }

        private void RbReleaseHalder()
        {
            Hero h = SotorBloodKeep.HalderTurned ? CampaignBehaviors.SotorMentorHeroes.Halder(false) : null;
            Agent was = _rbHalderFoe != null && _rbHalderFoe.IsActive() ? _rbHalderFoe : _halder != null && _halder.IsActive() ? _halder : null;
            if (h == null || !h.IsAlive || was == null) { RbFinish(); return; }

            _halder = RbRestand(was, FateHalder);
            _rbHalderFoe = null;
            if (_halder == null) { RbFinish(); return; }
            _rebel = Rebel.HalderRelease;
            _rbTimer = 0f;
            _rbHalderTalked = false;
            _rbHalderChoice = 0;
        }

        private void RbHalderEnds()
        {
            if (_rbHalderChoice == 2) SotorBloodEnd.TakeHalder("his mind wiped at your word");
            else
            {
                Agent h = _halder;
                _halder = null;
                RkKill(h);
                CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
            }
            SotorBloodPath.Set(SotorBloodEnd.KHalderEnd, _rbHalderChoice == 2 ? 2 : 1);
        }

        private void RbFinish()
        {
            if (_rebel == Rebel.AscTalk) return;
            RbPeace();
            if (SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 0 && _rbCountessChoice == 1)
            {
                SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 1);
                if (SotorBloodKeep.HalderTurned && SotorBloodPath.Get(SotorBloodEnd.KHalderEnd) == 0) SotorBloodEnd.TakeHalder("the Countess's gift");
            }
            if (SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 2) SotorBloodEnd.TakeCompanion(CampaignBehaviors.SotorMentorHeroes.Elder(false), "the Countess's puppet");
            if (SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 3) SotorBloodEnd.TakeCompanion(CampaignBehaviors.SotorMentorHeroes.Countess(false), "your puppet");
            SotorBloodPath.Set(SotorBloodPath.KSchism, SotorBloodPath.SchismCountess);
            SotorBloodPath.SetStep(SotorBloodPath.ElderFaced);
            try { SotorBloodEnd.Ascend(SotorBloodPath.Get(SotorBloodPath.KElderEnd), _elder); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the ascension's gifts failed ({ex.GetType().Name}): {ex.Message}"); }
            _rebel = Rebel.AscTalk;
            _rbTimer = 0f;
            _rbAscCountessDone = false;
            SotorLog.Info($"Blood Keep: Against the Elder is over (Rowan {SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan)}, the Elder {SotorBloodPath.Get(SotorBloodPath.KElderEnd)}, "
                          + $"the Countess {SotorBloodPath.Get(SotorCountessNight.KCountessEnd)}); the ascension.");
        }

        private void RbDone()
        {
            _rebel = Rebel.None;
            SotorBattleMusicView.End();
            RbUnaim();
            KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe);

            _countessOnCouch = false;

            Action reset = () => { KfClearEffects(); KfClearRaised(_elder, _rowan, _countess, _halder, _rbHalderFoe); KfClearFloor(); RbResetHall(); };
            if (_fade == 0) FadeThrough(reset, null);
            else reset();
            RkRestore();
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk != null)
                foreach (Agent a in new[] { _countess, _halder })
                    if (a != null) Uninteractable(talk).Remove(a);

            SotorLog.Info("Blood Keep: Against the Elder: done; the walk goes on.");
        }

        private void RbResetHall()
        {
            Team home = Mission.PlayerTeam;

            if (_elder != null)
            {
                KfWakeOut(_elder);
                try { if (_elder.IsActive()) _elder.FadeOut(true, false); } catch { }
                _elder = null;
            }
            if (YardElder)
                Try("the puppet Elder to the yard", () =>
                {
                    Vec2 rFace = new Vec2(-1f, 0f);
                    Vec3 spawner = SpotOr(SpRowanSpar, RowanYard, ref rFace);
                    PlaceYard(home, spawner, DummiesNear(spawner), rFace);
                });

            if (_rbHalderFoe != null)
            {
                Agent foe = _rbHalderFoe;
                _rbHalderFoe = null;
                KfWakeOut(foe);
                if (foe.IsActive())
                {
                    if (_halder == null || !_halder.IsActive()) _halder = foe;
                    else try { foe.FadeOut(true, false); } catch { }
                }
            }

            bool countess = _countess != null && _countess.IsActive();
            if (countess)
                Try("the Countess to her couch", () =>
                {
                    try { if (_countess.CurrentlyUsedGameObject != null) _countess.StopUsingGameObject(true); } catch { }
                    try { _countess.FadeOut(true, false); } catch { }
                    _countess = null;
                    _countessSeat = _countessSeat ?? FindNamedSeat(CountessSeatName);
                    if (_countessSeat != null)
                    {
                        MatrixFrame f = _countessSeat.GameEntity.GetGlobalFrame();
                        _countess = Spawn(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), f.origin, f.rotation.f.AsVec2, home, KeepCivilian);
                        Seat(_countess, _countessSeat);
                        _countessOnCouch = true;
                    }
                    else _countess = Spawn(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), Library, LibraryFacing, home, KeepCivilian);
                });
            if (_halder != null && _halder.IsActive())
                Try("Halder to his place", () =>
                {
                    try { _halder.FadeOut(true, false); } catch { }
                    _halder = null;
                    if (_countess != null && _countessOnCouch)
                    {
                        _halder = Spawn(HalderCharacter(), CouchBeside, GuardFacing(), home, KeepCivilian);
                        HalderGuards(CouchBeside);
                    }
                    else _halder = Spawn(HalderCharacter(), LibraryBeside, LibraryFacing, home, KeepCivilian);
                });

            KfGuardsFresh();
            KfTradesmenBack();

            CanTalkNow(_countess);
            CanTalkNow(_halder);
            SotorLog.Info($"Blood Keep: Against the Elder: the hall reset (the Elder {(YardElder ? "to the yard" : "gone")}, the Countess {(countess ? (_countessOnCouch ? "on her couch" : "in the library") : "gone")}, "
                          + $"Halder {(_halder != null && _halder.IsActive() ? "by her" : "gone")}).");
        }
    }
}
