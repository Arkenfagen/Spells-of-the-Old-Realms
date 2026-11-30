using System;
using SandBox.Conversation.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorServantInterludeSanctum : MissionLogic
    {
        private enum Step { None, Placing, Execution, Rising, Talk, Done, SparedTalk }

        internal bool Busy => _fade != 0 || _step == Step.Rising || _step == Step.Execution
                              || (_step == Step.Talk && Campaign.Current?.ConversationManager?.IsConversationInProgress == true);

        private Step _step;
        private Agent _risen;
        private bool _trial;
        private Vec3 _theirSpot;
        private Vec2 _theirFace;

        private const float FadeOutTime = 0.8f, BlackTime = 1.2f, FadeInTime = 2.0f;

        public override void AfterStart()
        {
            base.AfterStart();
            SotorServantInterlude.KillAsked = false;
            if (SotorMythicBaseMission.PreviewNow) return;
            try
            {
                SotorServantInterlude.CheckJournal("the Sanctum's walk in");

                if (SotorServantFlame.InYourPrisoners && SotorServantInterlude.Open && SotorServantTrial.Record == 0)
                    _trial = SotorServantTrial.Begin(Mission, SotorServantFlame.Find());

                else if (SotorServantTrial.SentencingOwed)
                    _trial = SotorServantTrial.BeginSentencing(Mission);

                else if (SotorServantTrial.EscapeDuelDue)
                    _trial = SotorServantTrial.BeginEscape(Mission);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: the walk in check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionTick(float dt)
        {
            if (_fade != 0)
            {
                TickFade(dt);
                return;
            }

            if (_trial || _step == Step.Execution) return;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            if (SotorServantInterlude.KillAsked)
            {
                SotorServantInterlude.KillAsked = false;
                BeginKill();
                return;
            }
            if (_step == Step.Talk)
            {

                _step = Step.Done;
                SotorServantInterlude.KilledLineSaid();
            }
            else if (_step == Step.SparedTalk)
            {

                _step = Step.None;
                SotorServantInterlude.SparedLineDue = false;
                Release();
            }
        }

        private void BeginKill()
        {
            Agent him = SotorServantSanctum.ServantAgent;
            Hero hero = SotorServant.Find();
            if (him == null || hero == null || !SotorServantInterlude.Open)
            {
                SotorLog.Warn("Servant interlude: no servant in this visit for the kill; the ask stays open.");
                return;
            }
            SotorServantSanctum.Current?.Hold(true);
            _step = Step.Placing;
            SotorLog.Info("Servant interlude: \"I'm still killing you.\"; to the ritual room.");
            FadeThrough(PlaceForExecution, ShowExecution);
        }

        private void PlaceForExecution()
        {
            SotorMythicBaseMission.WeddingPlaces(Mission.Scene, out Vec3 you, out Vec2 youFace, out Vec3 them, out Vec2 themFace);
            _theirSpot = them;
            _theirFace = themFace;
            Agent player = Agent.Main;
            if (player != null && player.IsActive())
            {
                player.TeleportToPosition(you + new Vec3(0f, 0f, 0.4f));
                player.LookDirection = new Vec3(youFace.x, youFace.y, 0f);
            }
            Agent him = SotorServantSanctum.ServantAgent;
            if (him != null && him.IsActive())
            {
                try { if (him.CurrentlyUsedGameObject != null) him.StopUsingGameObject(true); } catch { }
                Stand(him, them + new Vec3(0f, 0f, 0.3f), themFace);
            }
            SotorLog.Info($"Servant interlude: you at ({you.x:0.0}, {you.y:0.0}), the servant at ({them.x:0.0}, {them.y:0.0}).");
        }

        private void ShowExecution()
        {
            Hero hero = SotorServant.Find();
            if (hero == null || !hero.IsAlive)
            {
                Spared("no servant to execute");
                return;
            }
            try
            {
                _step = Step.Execution;
                var native = HeroExecutionSceneNotificationData.CreateForPlayerExecutingHero(hero, null);
                MBInformationManager.ShowSceneNotification(new SotorSpouseExecutionScene(native, null, executed =>
                {
                    _step = Step.None;
                    if (executed) FadeThrough(Rise, StartTalk);
                    else Spared("backed out");
                }));
                SotorLog.Info("Servant interlude: the execution scene.");
            }
            catch (Exception ex)
            {
                _step = Step.None;
                SotorLog.Warn($"Servant interlude: the execution scene failed ({ex.GetType().Name}): {ex.Message}");
                Spared("the scene failed");
            }
        }

        private void Spared(string why)
        {
            SotorLog.Info($"Servant interlude: the kill is off ({why}); his \"Lost your nerve?\" talk, then back to his broom.");
            _step = Step.None;
            FadeThrough(null, () =>
            {
                Agent him = SotorServantSanctum.ServantAgent;
                if (him == null || !him.IsActive() || !SotorServantInterlude.Open)
                {
                    Release();
                    return;
                }
                SotorServantInterlude.SparedLineDue = true;
                _step = Step.SparedTalk;
                try
                {
                    Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(him, false);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant interlude: his talk after the back out could not start ({ex.GetType().Name}): {ex.Message}");
                    _step = Step.None;
                    SotorServantInterlude.SparedLineDue = false;
                    Release();
                }
            });
        }

        private void Release()
        {
            Agent him = SotorServantSanctum.ServantAgent;
            try { him?.DisableScriptedMovement(); } catch { }
            SotorServantSanctum.Current?.Hold(false);
        }

        private bool _afterTrial;

        internal bool RaiseAfterTrial(Vec3 at, Vec2 face)
        {
            if (_fade != 0 || SotorServantSanctum.ServantAgent == null) return false;
            _afterTrial = true;
            _theirSpot = at;
            _theirFace = face.LengthSquared > 0.01f ? face : Vec2.Forward;
            SotorServantSanctum.Current?.Hold(true);
            SotorLog.Info("Servant interlude: \"Raise him\" after the courtroom duel; to black.");
            FadeThrough(Rise, StartTalk);
            return true;
        }

        private void Rise()
        {
            _step = Step.Rising;
            Agent old = SotorServantSanctum.ServantAgent;
            int how = _afterTrial ? SotorServantInterlude.EndRaisedPlain : SotorServantInterlude.EndKilled;
            if (!SotorServantInterlude.RaiseHim(_afterTrial ? "the court, after the duel" : "the Sanctum's ritual room", how))
            {
                SotorLog.Warn("Servant interlude: he could not be raised; he goes back to his broom and the ask stays open.");
                _step = Step.None;
                try { old?.DisableScriptedMovement(); } catch { }
                SotorServantSanctum.Current?.Hold(false);
                return;
            }
            Vec3 at = old != null && old.IsActive() ? old.Position : _theirSpot;
            Vec2 face = old != null && old.IsActive() && old.LookDirection.AsVec2.LengthSquared > 0.01f ? old.LookDirection.AsVec2.Normalized() : _theirFace;
            try { if (old != null && old.IsActive()) old.FadeOut(true, false); } catch { }
            Hero hero = SotorServant.Find();
            try
            {
                var build = new AgentBuildData(new SimpleAgentOrigin(hero.CharacterObject))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(face)
                    .NoHorses(true)
                    .CivilianEquipment(true)
                    .Controller(AgentControllerType.AI);
                try
                {
                    Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(hero.CharacterObject.Race, "_settlement");
                    if (monster != null) build.Monster(monster);
                }
                catch { }
                _risen = Mission.SpawnAgent(build);
                _risen?.FadeIn();
                if (_risen != null)
                {
                    SotorServantSanctum.Current?.Replace(_risen);
                    Stand(_risen, at + new Vec3(0f, 0f, 0.3f), face);
                }
                SotorLog.Info($"Servant interlude: he stands up a skeleton ({(_risen != null ? "his new body placed" : "NO BODY spawned")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: his new body could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StartTalk()
        {
            if (_risen == null || !_risen.IsActive() || !SotorServantInterlude.KilledLineDue)
            {
                _step = Step.Done;
                return;
            }
            _step = Step.Talk;
            try
            {
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(_risen, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: his line could not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Stand(Agent agent, Vec3 at, Vec2 face)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                agent.TeleportToPosition(at);
                agent.LookDirection = new Vec3(face.x, face.y, 0f);
                var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                agent.SetScriptedPositionAndDirection(ref wp, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: placing {agent.Character?.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Action _inBlack, _afterFade;
        private int _fade;
        private float _fadeTimer;

        private void FadeThrough(Action inBlack, Action afterFade)
        {
            _inBlack = inBlack;
            _afterFade = afterFade;
            _fade = 1;
            _fadeTimer = 0f;
        }

        private void TickFade(float dt)
        {
            _fadeTimer += dt;
            switch (_fade)
            {
                case 1:
                    Fade(true, FadeOutTime);
                    _fade = 2;
                    _fadeTimer = 0f;
                    break;
                case 2:
                    if (_fadeTimer < FadeOutTime + 0.1f) break;
                    try { _inBlack?.Invoke(); }
                    catch (Exception ex) { SotorLog.Warn($"Servant interlude: a step in the dark failed ({ex.GetType().Name}): {ex.Message}"); }
                    _fade = 3;
                    _fadeTimer = 0f;
                    break;
                case 3:
                    if (_fadeTimer < BlackTime) break;
                    Fade(false, FadeInTime);
                    _fade = 4;
                    _fadeTimer = 0f;
                    break;
                case 4:
                    if (_fadeTimer < FadeInTime * 0.5f) break;
                    _fade = 0;
                    Action after = _afterFade;
                    _inBlack = _afterFade = null;
                    try { after?.Invoke(); }
                    catch (Exception ex) { SotorLog.Warn($"Servant interlude: a step after the fade failed ({ex.GetType().Name}): {ex.Message}"); }
                    break;
            }
        }

        private void Fade(bool toBlack, float seconds)
        {
            try
            {
#if BL13
                var view = Mission.GetMissionBehavior<MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(seconds);
                else view?.BeginFadeIn(seconds);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(seconds);
                else ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant interlude: the fade failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            SotorServantInterlude.KillAsked = false;
            SotorServantInterlude.SparedLineDue = false;

            if (_fade != 0) Fade(false, 0.1f);
        }
    }
}
