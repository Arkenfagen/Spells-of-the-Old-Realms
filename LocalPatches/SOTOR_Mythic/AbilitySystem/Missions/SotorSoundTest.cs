using System;
using System.Collections.Generic;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public static class SotorSoundTest
    {
        internal static readonly string[] Candidates =
        {
            "event:/mission/ambient/battle/human_fight",
            "event:/mission/ambient/battle/weapons_fight",
            "event:/mission/ambient/battle/shields_fight",
            "event:/mission/ambient/battle/infantry_move",
            "event:/mission/ambient/battle/missile_volley",
            "event:/mission/ambient/battle/cavalry_move",
            "event:/mission/ambient/battle/horses_vocal",
            "event:/mission/ambient/battle/human_victory",
            "event:/mission/ambient/detail/building/keep_fight",
            "event:/map/ambient/node/siege",
            "event:/map/ambient/node/raid",
            "event:/map/ambient/node/burning_village",
            "event:/map/ambient/node/naval_battle_loop",
            "event:/map/ambient/node/settlements/2d/village_raided",
            "event:/mission/ambient/detail/warning_bells",
            "event:/mission/ambient/arena/ambience",
            "event:/mission/ambient/detail/arena_cheer",
        };
        private const float SoundAhead = 6f;
        private static int _i = -1;
        private static float _size = 250f;
        private static SoundEvent _playing;

        internal static void BattleParams(SoundEvent ev, float size)
        {
            if (ev == null) return;
            try { ev.SetParameter("battle_size", size); } catch { }
            try { ev.SetParameter("Crowd Size", size); } catch { }
            try { ev.SetParameter("MissionCombatMode", 1f); } catch { }
            try { ev.SetParameter("Distance", 20f); } catch { }
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("sound_test", "sotor")]
        public static string Run(List<string> args)
        {
            string cmd = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "list";
            if (cmd == "list")
            {
                var lines = new List<string>();
                for (int k = 0; k < Candidates.Length; k++)
                    lines.Add($"{k}: {Candidates[k]}{(SoundEvent.GetEventIdFromString(Candidates[k]) < 0 ? "  (not in the game)" : "")}");
                return "sotor.sound_test next|prev|<n>|again|size <n>|stop\n" + string.Join("\n", lines);
            }
            if (cmd == "stop") { Stop(); return "Silence."; }
            if (cmd == "size")
            {
                if (args.Count > 1 && float.TryParse(args[1], out float s)) _size = s;
                return $"Battle size {_size} for the next play.";
            }
            if (Mission.Current?.Scene == null || Agent.Main == null || !Agent.Main.IsActive()) return "In a mission, on foot, please.";
            if (cmd == "next") _i = (_i + 1) % Candidates.Length;
            else if (cmd == "prev") _i = (_i - 1 + Candidates.Length) % Candidates.Length;
            else if (cmd != "again" && int.TryParse(cmd, out int n)) _i = Math.Max(0, Math.Min(Candidates.Length - 1, n));
            if (_i < 0) _i = 0;
            return Play(Candidates[_i]);
        }

        private static string Play(string path)
        {
            Stop();
            int id = SoundEvent.GetEventIdFromString(path);
            if (id < 0) return $"{_i}: {path} is not in the game (try next).";
            try
            {
                Vec3 ahead = Agent.Main.Position + Agent.Main.LookDirection.NormalizedCopy() * SoundAhead;
                _playing = SoundEvent.CreateEvent(id, Mission.Current.Scene);
                BattleParams(_playing, _size);
                _playing?.SetPosition(ahead);
                _playing?.Play();
                SotorLog.Info($"Sound test: {_i} {path} at size {_size}.");
                return $"{_i}: {path} (size {_size}), {SoundAhead} m ahead of you.";
            }
            catch (Exception ex)
            {
                return $"{_i}: {path} failed ({ex.GetType().Name}): {ex.Message}";
            }
        }

        private static void Stop()
        {
            try { _playing?.Stop(); _playing?.Release(); } catch { }
            _playing = null;
        }
    }
}
