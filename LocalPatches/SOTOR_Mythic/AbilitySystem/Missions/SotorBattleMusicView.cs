using System;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorBattleMusicView : MissionView, IMusicHandler
    {
        internal static SotorBattleMusicView Current;
        private readonly bool _siege, _quietBetween;
        private bool _playing, _silenced;

        public SotorBattleMusicView(bool siege, bool quietBetween = true)
        {
            _siege = siege;
            _quietBetween = quietBetween;
        }

        bool IMusicHandler.IsPausable => false;

        private MusicTheme _theme = (MusicTheme)(-1);
        private float _restartIn;

        void IMusicHandler.OnUpdated(float dt)
        {
            if (!_playing) return;
            try
            {
                psai.net.PsaiInfo info = psai.net.PsaiCore.Instance.GetPsaiInfo();
                if (info.effectiveThemeId >= 0)
                {
                    _restartIn = 0f;
                    if (float.IsNaN(info.currentIntensity)) MBMusicManager.Current.ChangeCurrentThemeIntensity(MusicParameters.MinIntensity);
                    else if (info.currentIntensity < MusicParameters.MinIntensity)
                        MBMusicManager.Current.ChangeCurrentThemeIntensity(MusicParameters.MinIntensity - info.currentIntensity);
                    return;
                }

                _restartIn += dt;
                if (_restartIn < 2f || (int)_theme < 0) return;
                _restartIn = 0f;
                MBMusicManager.Current.StartTheme(_theme, MusicParameters.DefaultStartIntensity, false);
                SotorLog.Info($"Battle music: the theme {_theme} had stopped; started again.");
            }
            catch (Exception ex)
            {
                if (_restartIn >= 0f) SotorLog.Warn($"Battle music: keeping the theme alive failed ({ex.GetType().Name}): {ex.Message}");
                _restartIn = -1000f;
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (!_playing || affectedAgent == null || !affectedAgent.IsHuman) return;
            try
            {
                bool mine = affectedAgent.IsMine;
                bool friendly = mine || (affectedAgent.Team != null && Mission.PlayerTeam != null && affectedAgent.Team.Side == Mission.PlayerTeam.Side);
                float lift = friendly ? MusicParameters.FriendlyTroopDeadEffectOnIntensity : MusicParameters.EnemyTroopDeadEffectOnIntensity;
                if (mine) lift *= MusicParameters.PlayerTroopDeadEffectMultiplierOnIntensity;
                MBMusicManager.Current?.ChangeCurrentThemeIntensity(lift);
            }
            catch { }
        }

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            Current = this;
            if (!_quietBetween) return;
            Carry c = _carried;
            _carried = null;
            if (c != null && unchecked(Environment.TickCount - c.Made) < CarryStale && TakeUp(c)) return;
            Silence();
        }

        private bool _carryOn;
        private static Carry _carried;
        private const float CarryFor = 60f;
        private const int CarryStale = 180000;

        internal static void CarryOn() { if (Current != null) Current._carryOn = true; }

        private sealed class Carry : IMusicHandler
        {
            internal readonly MusicTheme Theme;
            internal readonly int Made = Environment.TickCount;
            private float _held;
            internal Carry(MusicTheme theme) { Theme = theme; }
            bool IMusicHandler.IsPausable => false;

            void IMusicHandler.OnUpdated(float dt)
            {
                if (_carried != this) return;
                _held += dt;
                Mission m = Mission.Current;
                bool ours = m == null || m.GetMissionBehavior<SotorKeepRoad>() != null || m.GetMissionBehavior<SotorCountessReturns>() != null;
                if (!ours || _held > CarryFor) { Release(ours ? "nothing took it up" : "another mission began"); return; }
                try
                {
                    psai.net.PsaiInfo info = psai.net.PsaiCore.Instance.GetPsaiInfo();
                    if (info.effectiveThemeId >= 0 && !float.IsNaN(info.currentIntensity) && info.currentIntensity < MusicParameters.MinIntensity)
                        MBMusicManager.Current.ChangeCurrentThemeIntensity(MusicParameters.MinIntensity - info.currentIntensity);
                }
                catch { }
            }

            private void Release(string why)
            {
                _carried = null;
                try
                {
                    var music = MBMusicManager.Current;
                    if (music != null) { music.DeactivateBattleMode(); music.OnBattleMusicHandlerFinalize(); }
                }
                catch { }
                SotorLog.Info($"Battle music: the carried theme {Theme} let go ({why}).");
            }
        }

        private bool TakeUp(Carry c)
        {
            try
            {
                var music = MBMusicManager.Current;
                if (music == null) return false;
                music.ActivateBattleMode();
                music.OnBattleMusicHandlerInit(this);
                _handlerOn = true;
                _theme = c.Theme;
                _restartIn = 0f;
                psai.net.PsaiInfo info = psai.net.PsaiCore.Instance.GetPsaiInfo();
                bool still = info.effectiveThemeId >= 0;
                if (!still) music.StartTheme(_theme, MusicParameters.DefaultStartIntensity, false);
                _playing = true;
                SotorLog.Info($"Battle music: the theme {_theme} carried in from the last mission, "
                              + (still ? "still playing (psai theme " + info.effectiveThemeId + ")." : "begun again (psai had dropped it over the load)."));
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Battle music: taking up the carried theme failed ({ex.GetType().Name}): {ex.Message}; begun afresh.");
                _handlerOn = _playing = false;
                return false;
            }
        }

        internal static void Begin(int size = 300) { if (Current == null) return; Current._wanted = size; Current.StartTheme(size); }

        private const float RetryEvery = 2f;
        private int _wanted;
        private float _retryIn;
        private bool _failLogged;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_wanted <= 0 || _playing) return;
            _retryIn -= dt;
            if (_retryIn > 0f) return;
            _retryIn = RetryEvery;
            StartTheme(_wanted);
        }

        internal static void End() => Current?.StopTheme();

        private void Silence()
        {
            try
            {
                var music = MBMusicManager.Current;
                if (music == null || _silenced) return;
                music.DeactivateCurrentMode();
                music.OnSilencedMusicHandlerInit(this);
                _silenced = true;
            }
            catch (Exception ex) { SotorLog.Warn($"Battle music: the game's music could not be silenced ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void StartTheme(int size)
        {
            if (_playing) return;
            try
            {
                var music = MBMusicManager.Current;
                if (music == null) return;
                if (_silenced) { music.OnSilencedMusicHandlerFinalize(); _silenced = false; }
                if (!_handlerOn)
                {
                    music.DeactivateCurrentMode();
                    music.ActivateBattleMode();
                    music.OnBattleMusicHandlerInit(this);
                    _handlerOn = true;
                }

                if (Mission.MusicCulture == null)
                {
                    BasicCultureObject culture = TaleWorlds.CampaignSystem.Settlements.Settlement.CurrentSettlement?.Culture
                                                 ?? TaleWorlds.CampaignSystem.Hero.MainHero?.Culture
                                                 ?? Game.Current?.PlayerTroop?.Culture;
                    if (culture != null) Mission.MusicCulture = culture;
                }
                bool pagan = false;
                MusicTheme theme = _siege ? music.GetSiegeTheme(Mission.MusicCulture) : music.GetBattleTheme(Mission.MusicCulture, size, out pagan);
                music.StartTheme(theme, MusicParameters.DefaultStartIntensity, false);
                _theme = theme;
                _restartIn = 0f;
                _playing = true;
                SotorLog.Info($"Battle music: {(_siege ? "the siege" : "the battle")} theme {theme} begins (culture {Mission.MusicCulture?.StringId ?? "none"}).");
            }
            catch (Exception ex)
            {
                if (!_failLogged) SotorLog.Warn($"Battle music: the theme could not start ({ex.GetType().Name}): {ex.Message}; tried again every {RetryEvery:0} s.");
                _failLogged = true;
            }
        }

        private bool _handlerOn;

        private void StopTheme()
        {
            _wanted = 0;
            if (!_playing && !_handlerOn) return;
            try
            {
                var music = MBMusicManager.Current;
                if (music == null) return;
                music.DeactivateBattleMode();
                music.OnBattleMusicHandlerFinalize();
                _playing = false;
                _handlerOn = false;
                SotorLog.Info("Battle music: the fight is over; silence.");
            }
            catch (Exception ex) { SotorLog.Warn($"Battle music: the theme could not stop ({ex.GetType().Name}): {ex.Message}"); }
            if (_quietBetween) Silence();
        }

        public override void OnMissionScreenFinalize()
        {
            base.OnMissionScreenFinalize();
            try
            {
                var music = MBMusicManager.Current;
                if (music != null)
                {
                    if (_carryOn && _playing && _handlerOn)
                    {

                        var c = new Carry(_theme);
                        _carried = c;
                        music.OnBattleMusicHandlerInit(c);
                        SotorLog.Info($"Battle music: the theme {_theme} carried on into the next mission.");
                    }
                    else if (_playing || _handlerOn) { music.DeactivateBattleMode(); music.OnBattleMusicHandlerFinalize(); }
                    if (_silenced) music.OnSilencedMusicHandlerFinalize();
                }
            }
            catch { }
            _carryOn = false;
            _playing = _silenced = _handlerOn = false;
            if (Current == this) Current = null;
        }
    }
}
