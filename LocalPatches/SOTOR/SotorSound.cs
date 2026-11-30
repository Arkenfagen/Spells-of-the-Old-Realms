using System;
using System.IO;
using TaleWorlds.Engine;

namespace SOTOR
{

    public static class SotorSound
    {
        private const string ProgrammerEvent = "event:/Extra/voiceover";
        private static SoundEvent _last;
        private static readonly System.Collections.Generic.Dictionary<string, SoundEvent> _slots = new System.Collections.Generic.Dictionary<string, SoundEvent>();

        public static void Play2DInSlot(string slot, string moduleSound, string oggFile, string module = "SOTOR")
        {
            try
            {
                if (_slots.TryGetValue(slot, out SoundEvent old) && old != null && old.IsValid)
                {
                    if (old.IsPlaying()) old.Stop();
                    if (old != _last) old.Release();
                }
            }
            catch { }
            _slots.Remove(slot);
            Play2D(moduleSound, oggFile, module);
            if (_last != null) _slots[slot] = _last;
        }

        public static void Play2D(string moduleSound, string oggFile, string module = "SOTOR")
        {
            bool played = false;
            string how = "";
            try
            {
                string path = System.IO.Path.Combine(TaleWorlds.ModuleManager.ModuleHelper.GetModuleFullPath(module), "ModuleSounds", oggFile);
                if (File.Exists(path))
                {
                    if (_last != null && _last.IsValid && !_last.IsPlaying()) _last.Release();
                    SoundEvent e = SoundEvent.CreateEventFromExternalFile(ProgrammerEvent, path, null, false, false);
                    played = e != null && e.IsValid && e.Play();
                    _last = e;
                    how = $"file {path}: valid={e?.IsValid}, play={played}";
                }
                else
                {
                    how = $"file {path} missing";
                }
            }
            catch (Exception ex)
            {
                how = $"file play threw {ex.GetType().Name}: {ex.Message}";
            }

            if (!played)
            {
                try
                {
                    int id = SoundEvent.GetEventIdFromString(moduleSound);
                    bool ok = id >= 0 && SoundEvent.PlaySound2D(id);
                    how += $"; PlaySound2D({moduleSound}) id={id} -> {ok}";
                    played = ok;
                }
                catch (Exception ex)
                {
                    how += $"; PlaySound2D threw {ex.GetType().Name}: {ex.Message}";
                }
            }
            if (played) SotorLog.Debug($"Sound: {moduleSound}: {how}.");
            else SotorLog.Info($"Sound: {moduleSound} did not play: {how}.");
        }
    }
}
