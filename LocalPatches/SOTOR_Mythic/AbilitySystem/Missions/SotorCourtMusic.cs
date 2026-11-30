using System;
using System.IO;
using TaleWorlds.Engine;

namespace SOTOR.AbilitySystem.Missions
{

    internal static class SotorCourtMusic
    {
        private const string File = "sotor_court_music.ogg", ProgrammerEvent = "event:/Extra/voiceover";
        private static SoundEvent _track;
        private static bool _on;
        private static int _plays;

        internal static bool On => _on;

        internal static void Start(string why)
        {
            if (_on) return;
            _on = true;
            _plays = 0;
            HushNative(true);
            PlayOnce();
            SotorLog.Info($"Court music: on ({why}).");
        }

        private static int _hushLogs;
        private static bool _pausedByUs;
        private static readonly HarmonyLib.AccessTools.FieldRef<TaleWorlds.MountAndBlade.MBMusicManager, bool> SystemPaused =
            HarmonyLib.AccessTools.FieldRefAccess<TaleWorlds.MountAndBlade.MBMusicManager, bool>("_systemPaused");

        private static void HushNative(bool now)
        {
            try
            {
                var manager = TaleWorlds.MountAndBlade.MBMusicManager.Current;
                if (now && manager != null && !SystemPaused(manager))
                {
                    manager.PauseMusicManagerSystem();
                    _pausedByUs = true;
                    SotorLog.Info("Court music: native's music manager paused under it.");
                }
                psai.net.PsaiInfo info = psai.net.PsaiCore.Instance.GetPsaiInfo();
                if (info.effectiveThemeId < 0) return;
                psai.net.PsaiCore.Instance.StopMusic(true, now ? 1.5f : 0.3f);
                if (_hushLogs++ < 5) SotorLog.Info($"Court music: native's theme (psai {info.effectiveThemeId}) faded out under it.");
            }
            catch (Exception ex)
            {
                if (now) SotorLog.Warn($"Court music: native's music could not be faded out ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void LetNativeGo()
        {
            if (!_pausedByUs) return;
            _pausedByUs = false;
            try
            {
                TaleWorlds.MountAndBlade.MBMusicManager.Current?.UnpauseMusicManagerSystem();
                SotorLog.Info("Court music: native's music manager let go.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Court music: native's music manager could not be let go ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void Stop(string why)
        {
            LetNativeGo();
            if (!_on) return;
            _on = false;
            try { if (_track != null && _track.IsValid && _track.IsPlaying()) _track.Stop(); } catch { }
            _track = null;
            SotorLog.Info($"Court music: off ({why}, played {_plays} time(s)).");
        }

        internal static void Tick()
        {

            if (!_on)
            {
                LetNativeGo();
                return;
            }
            HushNative(false);
            try
            {

                int since = unchecked(Environment.TickCount - _startedAt);
                if (since < 2000) return;
                if (_track != null && _track.IsValid && _track.IsPlaying()) return;

                if (since < 60000)
                {
                    Stop($"it stopped after {since / 1000} s, short of the track's length");
                    return;
                }
                try { if (_track != null && _track.IsValid) _track.Release(); } catch { }
                _track = null;
                PlayOnce();
            }
            catch (Exception ex)
            {
                _on = false;
                LetNativeGo();
                SotorLog.Warn($"Court music: the loop failed ({ex.GetType().Name}): {ex.Message}; off.");
            }
        }

        private static int _startedAt;

        private static void PlayOnce()
        {
            _plays++;
            _startedAt = Environment.TickCount;
            try
            {
                string path = System.IO.Path.Combine(TaleWorlds.ModuleManager.ModuleHelper.GetModuleFullPath("SOTOR_Mythic"), "ModuleSounds", File);
                if (!System.IO.File.Exists(path))
                {
                    _on = false;
                    SotorLog.Warn($"Court music: {path} is missing; no music.");
                    return;
                }
                SoundEvent e = SoundEvent.CreateEventFromExternalFile(ProgrammerEvent, path, null, false, false);
                bool played = e != null && e.IsValid && e.Play();
                _track = played ? e : null;
                if (!played)
                {
                    _on = false;
                    SotorLog.Warn($"Court music: {File} did not play (valid={e?.IsValid}); no music.");
                }
                else if (_plays > 1) SotorLog.Info($"Court music: from the top (play {_plays}).");
            }
            catch (Exception ex)
            {
                _on = false;
                SotorLog.Warn($"Court music: {File} could not play ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
