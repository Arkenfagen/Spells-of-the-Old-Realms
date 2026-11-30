using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorVoiceSampler
    {
        private const string ServicesType = "VoiceActingPatch.FishServices";
        private const string AliasName = "SOTOR voice sample ";
        private const double Every = 8.0, CleanupAfter = 30.0;
        private static readonly string[] SampleLines =
            { "sotor_voice_sample_1", "sotor_voice_sample_2", "sotor_voice_sample_3", "sotor_voice_sample_4", "sotor_voice_sample_5" };

        private static List<(string Id, string Pools, string Gender)> _voices;
        private static int _next, _last;
        private static double _nextAt;
        private static readonly Stopwatch Clock = new Stopwatch();
        private static readonly List<string> Aliases = new List<string>();
        private static bool _running;

        [CommandLineFunctionality.CommandLineArgumentFunction("voice_samples", "sotor")]
        public static string Samples(List<string> args)
        {
            try
            {
                object store = Store();
                object config = AccessTools.Property(AccessTools.TypeByName(ServicesType), "Config")?.GetValue(null);
                if (store == null || config == null) return "VoiceActingPatchRemake is not loaded (or renamed its voice store); nothing to sample.";
                CleanUp(store);
                if (args != null && args.Count > 0 && args[0].Equals("stop", StringComparison.OrdinalIgnoreCase))
                {
                    _running = false;
                    return "Voice samples stopped.";
                }
                _voices = Voices(config);
                if (_voices.Count == 0) return "The voice acting mod's config lists no voices.";
                int first = args != null && args.Count > 0 && int.TryParse(args[0], out int f) ? Math.Max(1, f) : 1;
                int count = args != null && args.Count > 1 && int.TryParse(args[1], out int c) ? Math.Max(1, c) : _voices.Count;
                _next = Math.Min(first, _voices.Count) - 1;
                _last = Math.Min(_voices.Count, _next + count) - 1;
                _nextAt = 0;
                Clock.Restart();
                if (!_running)
                {
                    _running = true;
                    SotorNextFrame.Run(Tick);
                }
                return $"Sampling voices {_next + 1}-{_last + 1} of {_voices.Count}, one every {Every:0} s. "
                       + "sotor.voice_samples <first> <count> picks a range; sotor.voice_samples stop ends it.";
            }
            catch (Exception ex)
            {
                return $"Voice samples failed ({ex.GetType().Name}): {ex.Message}";
            }
        }

        private static void Tick()
        {
            if (!_running) return;
            try
            {
                double now = Clock.Elapsed.TotalSeconds;
                if (_next > _last)
                {
                    if (now >= _nextAt + CleanupAfter)
                    {
                        _running = false;
                        CleanUp(Store());
                        InformationManager.DisplayMessage(new InformationMessage("Voice samples done."));
                        return;
                    }
                }
                else if (now >= _nextAt)
                {
                    _nextAt = now + Every;
                    Play(_next);
                    _next++;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice samples: a step failed ({ex.GetType().Name}): {ex.Message}");
            }
            SotorNextFrame.Run(Tick);
        }

        private static void Play(int index)
        {
            var (id, pools, gender) = _voices[index];
            object store = Store();
            string name = AliasName + (index + 1);
            string key = "alias:" + name.ToLowerInvariant();
            AccessTools.Method(store.GetType(), "Set", new[] { typeof(string), typeof(string) })?.Invoke(store, new object[] { key, id });
            Aliases.Add(key);
            string users = UsersOf(store, id);
            InformationManager.DisplayMessage(new InformationMessage(
                $"Voice {index + 1}/{_voices.Count}: {id} ({pools}){(users.Length > 0 ? " - used by " + users : "")}", Colors.Cyan));
            string line = SotorText.Get(SampleLines[MBRandom.RandomInt(SampleLines.Length)]);
            if (!SotorVoiceActingCompat.Enqueue(line, null, gender, null, name, null, "SOTOR.VoiceSample"))
                InformationManager.DisplayMessage(new InformationMessage("  (the voice mod's line queue is not there; no sound)"));
            SotorLog.Info($"Voice samples: {index + 1}/{_voices.Count} {id} ({pools}).");
        }

        private static List<(string Id, string Pools, string Gender)> Voices(object config)
        {
            var order = new List<string>();
            var pools = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            void Add(object list, string pool)
            {
                if (!(list is IEnumerable ids)) return;
                foreach (object o in ids)
                {
                    string id = (o as string)?.Trim();
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!pools.TryGetValue(id, out var p)) { pools[id] = p = new List<string>(); order.Add(id); }
                    if (!p.Contains(pool)) p.Add(pool);
                }
            }
            Add(Read(config, "PoolMale"), "male");
            Add(Read(config, "PoolFemale"), "female");
            if (Read(config, "CultureVoicePools") is IDictionary cultures)
                foreach (DictionaryEntry e in cultures)
                {
                    string culture = e.Key as string;
                    Add(Read(e.Value, "PoolMale"), culture + " male");
                    Add(Read(e.Value, "Male"), culture + " male");
                    Add(Read(e.Value, "PoolFemale"), culture + " female");
                    Add(Read(e.Value, "Female"), culture + " female");
                }
            return order.Select(id => (id, string.Join(", ", pools[id]),
                pools[id].Any(p => p.EndsWith("female", StringComparison.Ordinal)) && !pools[id].Any(p => p.EndsWith(" male", StringComparison.Ordinal) || p == "male")
                    ? "female" : "male")).ToList();
        }

        private static object Read(object target, string property) =>
            target == null ? null : AccessTools.Property(target.GetType(), property)?.GetValue(target);

        private static object Store() => AccessTools.Property(AccessTools.TypeByName(ServicesType), "StickyStore")?.GetValue(null);

        private static Dictionary<string, string> Map(object store) =>
            store == null ? null : AccessTools.Field(store.GetType(), "_map")?.GetValue(store) as Dictionary<string, string>;

        private static object Sync(object store, object map) => AccessTools.Field(store.GetType(), "_lock")?.GetValue(store) ?? map;

        private static string UsersOf(object store, string id)
        {
            var map = Map(store);
            if (map == null) return "";
            List<string> keys;
            lock (Sync(store, map)) keys = map.Where(kv => string.Equals(kv.Value, id, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
            var names = new List<string>();
            foreach (string k in keys)
            {
                if (k.StartsWith("alias:" + AliasName.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase)) continue;
                int colon = k.IndexOf(':');
                string who = colon >= 0 ? k.Substring(colon + 1) : k;
                string shown = who;
                try
                {
                    shown = MBObjectManager.Instance?.GetObject<Hero>(who)?.Name?.ToString()
                            ?? MBObjectManager.Instance?.GetObject<CharacterObject>(who)?.Name?.ToString() ?? who;
                }
                catch
                {

                }
                if (!names.Contains(shown)) names.Add(shown);
            }
            string list = string.Join(", ", names.Take(3));
            return names.Count > 3 ? list + $" and {names.Count - 3} more" : list;
        }

        private static void CleanUp(object store)
        {
            if (store == null) return;
            MethodInfoCache remove = new MethodInfoCache(store);
            var map = Map(store);
            var keys = new List<string>(Aliases);
            if (map != null)
                lock (Sync(store, map)) keys.AddRange(map.Keys.Where(k => k.StartsWith("alias:" + AliasName.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase)));
            foreach (string k in keys.Distinct()) remove.Remove(k);
            Aliases.Clear();
        }

        private sealed class MethodInfoCache
        {
            private readonly object _store;
            private readonly System.Reflection.MethodInfo _remove;

            public MethodInfoCache(object store)
            {
                _store = store;
                _remove = AccessTools.Method(store.GetType(), "Remove", new[] { typeof(string) });
            }

            public void Remove(string key) => _remove?.Invoke(_store, new object[] { key });
        }
    }
}
