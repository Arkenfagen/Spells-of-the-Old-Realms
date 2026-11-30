using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorVoiceActingCompat
    {
        private const string StoreOwnerType = "VoiceActingPatch.FishServices";

        private static readonly (string character, string voice)[] Preferences =
        {

            (SotorMentorDialogs.LichId, "ebe9f917b91a47949e4f44cc12f27ab3"),
            (SotorMentorHeroes.VeiledLichId, "beef5e71c7a5499e93df9d0c4217248f"),
            (SotorMentorDialogs.VisitingLichId, "703a1a4b207d48ef9631d2ff51de3bb4"),
            (SotorMentorDialogs.VampireId, "a3edf6f36db34903a0644b9f9130b47a"),
            (SOTOR.AbilitySystem.Missions.SotorGravemootPreview.MasterId, "0d28190495244693842caeebf14b92f5"),
            (SotorMentorHeroes.WraithId, "1a3c0d9ebd054f5dab9d56bb06e40d4e"),
            (SOTOR.AbilitySystem.Missions.SotorGravemootMarket.VendorId, "8e72511667aa47d0aeb4323f33c18a0a"),
            (SotorMentorHeroes.CountId, "ec32e100822641ecb99ef39d1aca633d"),
            (SotorMentorHeroes.VashChampionId, "5fb36f26cc4b44b1b60546bc4a7c6967"),
            (SOTOR.AbilitySystem.Missions.SotorGravemootMarket.KidId, "a8b3f85073374110a48a3f1ba3d400f7"),

            (SOTOR.AbilitySystem.Missions.SotorVampireHouse.CountessId, "0f1e74001f2546fba2764f3099e81569"),
            (SOTOR.AbilitySystem.Missions.SotorVampireHouse.RowanId, RowanVoice),

            (SotorHunterHideout.InquisitorId, "e5300695a39a4f1e9090fae9da774d9a"),

            (SOTOR.AbilitySystem.Missions.SotorBloodKeepMission.HalderId, "47ac719053ea4d5cb5d02cad6837bca7"),

            (SotorMentorHeroes.CalibanId, CalibanVoice),

            (SotorMentorHeroes.FlameId, "9b2470e9e4f9428d924e0d43a14f479b"),

            (SotorMentorHeroes.ServantId, "549dc86f83e44b0fa15f6c0842486178"),

            (SOTOR.AbilitySystem.Missions.SotorServantSanctum.WraithTroop, "1a3c0d9ebd054f5dab9d56bb06e40d4e"),
        };

        internal const string RowanVoice = "60d6c96c434b47f780a642792c3aa288";

        private static System.Collections.Generic.IEnumerable<(string character, string voice)> DynamicPreferences()
        {
            string name = null;
            try { name = SotorHunterHideout.RowanAnyState?.Name?.ToString(); } catch { }
            string key = AliasKey(name);
            if (key != null) yield return (key, RowanVoice);
        }

        private static string AliasKey(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return null;
            var sb = new System.Text.StringBuilder(displayName.Length);
            bool space = true;
            foreach (char c in displayName.Trim())
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!space) { sb.Append(' '); space = true; }
                }
                else
                {
                    sb.Append(char.ToLowerInvariant(c));
                    space = false;
                }
            }
            string n = sb.ToString().Trim();
            return n.Length == 0 ? null : "alias:" + n;
        }

        private static readonly System.Collections.Generic.Dictionary<string, int> Rounds = new System.Collections.Generic.Dictionary<string, int>
        {
            [SotorMentorDialogs.VampireId] = 2,
            [SotorMentorHeroes.VeiledLichId] = 3,
            [SotorMentorDialogs.LichId] = 2,
        };

        private const string RequestType = "VoiceActingPatch.VoiceLineRequest", ManagerType = "VoiceActingPatch.StandaloneVoiceManager";
        private static bool _speakChecked, _speakReady;
        private static Type _request;
        private static PropertyInfo _manager;
        private static MethodInfo _enqueue;

        public static void Speak(TaleWorlds.MountAndBlade.Agent agent, TaleWorlds.CampaignSystem.CharacterObject character, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || character == null) return;

            agent = null;
            var hero = character.HeroObject;
            Enqueue(text, hero?.StringId ?? character.StringId, (hero?.IsFemale ?? character.IsFemale) ? "female" : "male",
                character.Culture?.StringId, (hero?.Name ?? character.Name)?.ToString(), agent, "SOTOR.Ribbon");
        }

        internal static bool Enqueue(string text, string characterKey, string gender, string culture, string displayName,
            TaleWorlds.MountAndBlade.Agent agent, string speakerType)
        {
            if (string.IsNullOrWhiteSpace(text) || !SpeakReady()) return false;
            try
            {
                object request = Activator.CreateInstance(_request, true);
                SetField(request, "Text", text);
                SetField(request, "CharacterKey", characterKey);
                SetField(request, "PathVoiceId", null);
                SetField(request, "Gender", gender);
                SetField(request, "CultureKey", culture);
                SetField(request, "DisplayName", displayName);
                SetField(request, "FacialAgent", agent);
                SetField(request, "SpeakerTypeName", speakerType);
                SetField(request, "FacialAgentName", agent?.Name);
                object manager = _manager.GetValue(null);
                if (manager == null) return false;
                _enqueue.Invoke(manager, new[] { request });
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: a line was not voiced ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private static bool SpeakReady()
        {
            if (_speakChecked) return _speakReady;
            _speakChecked = true;
            try
            {
                _request = AccessTools.TypeByName(RequestType);
                Type manager = AccessTools.TypeByName(ManagerType);
                _manager = manager == null ? null : AccessTools.Property(manager, "Instance");
                _enqueue = manager == null || _request == null ? null : AccessTools.Method(manager, "EnqueueSequential", new[] { _request });
                _speakReady = _request != null && _manager != null && _enqueue != null;
                if (_speakReady) TurnOurLinesDown(manager);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: its line queue could not be read ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info(_speakReady ? "Voice Acting compat: the Gravemoot's ribbons are voiced."
                : "Voice Acting compat: no voice line queue (the mod not loaded, or renamed) - ribbons stay silent.");
            return _speakReady;
        }

        private static void SetField(object target, string name, object value) =>
            AccessTools.Field(target.GetType(), name)?.SetValue(target, value);

        private const float OurVolume = 0.5f;
        private static bool _volumeTried;

        private static void TurnOurLinesDown(Type manager)
        {
            if (_volumeTried || manager == null || _request == null) return;
            _volumeTried = true;
            try
            {
                MethodInfo play = AccessTools.GetDeclaredMethods(manager).FirstOrDefault(m => m.Name == "Play"
                    && m.GetParameters().Length == 4 && m.GetParameters()[1].ParameterType == _request);
                if (play == null)
                {
                    SotorLog.Warn("Voice Acting compat: its player was not found; SOTOR's lines play at full volume.");
                    return;
                }
                new Harmony("sotor.voiceacting.volume").Patch(play, postfix: new HarmonyMethod(typeof(SotorVoiceActingCompat), nameof(PlayPostfix)));
                SotorLog.Info($"Voice Acting compat: SOTOR's lines play at {OurVolume:P0}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: its volume could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void PlayPostfix(object __result, object request)
        {
            try
            {
                if (__result == null || request == null) return;
                string type = AccessTools.Field(request.GetType(), "SpeakerTypeName")?.GetValue(request) as string;
                if (type == null || !type.StartsWith("SOTOR.", StringComparison.Ordinal)) return;
                object player = AccessTools.Field(__result.GetType(), "Player")?.GetValue(__result);
                if (player != null) AccessTools.Property(player.GetType(), "Volume")?.SetValue(player, OurVolume);
            }
            catch
            {

            }
        }

        private static bool _lateGuardTried, _lateLogged;

        private static void GuardLateLines()
        {
            if (_lateGuardTried) return;
            _lateGuardTried = true;
            try
            {
                Type manager = AccessTools.TypeByName(ManagerType);
                MethodInfo target = manager == null ? null : AccessTools.Method(manager, "TryPlayConversationSoundEvent");
                if (target == null)
                {
                    SotorLog.Info("Voice Acting compat: no conversation lip sync found to guard (the mod not loaded, or changed).");
                    return;
                }
                new Harmony("sotor.voiceacting.lateline").Patch(target, prefix: new HarmonyMethod(typeof(SotorVoiceActingCompat), nameof(LateLinePrefix)));
                SotorLog.Info("Voice Acting compat: a line whose talk has closed plays without lip sync (the late-voice guard).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: the late-voice guard failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static bool LateLinePrefix(object session, ref bool __result)
        {
            try
            {
                var agent = session == null ? null
                    : AccessTools.Field(session.GetType(), "FacialAgent")?.GetValue(session) as TaleWorlds.MountAndBlade.Agent;
                if (agent == null) return true;
                var talk = TaleWorlds.CampaignSystem.Campaign.Current?.ConversationManager;
                bool inTalk = talk != null && talk.IsConversationInProgress && agent.IsActive()
                              && talk.ConversationAgents.Any(a => ReferenceEquals(a, agent));
                if (inTalk) return true;
                __result = false;
                if (!_lateLogged)
                {
                    _lateLogged = true;
                    SotorLog.Info($"Voice Acting compat: a late line for {agent.Character?.StringId} after its talk closed; played without lip sync.");
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static readonly System.Collections.Generic.Dictionary<string, double> VoiceSpeeds =
            new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                [CalibanVoice] = 1.35,
                ["9b2470e9e4f9428d924e0d43a14f479b"] = 1.2,
            };

        private static bool _speedTried;

        private static void SpeedUpVoices()
        {
            if (_speedTried) return;
            _speedTried = true;
            try
            {
                Type pack = AccessTools.TypeByName("VoiceActingPatch.MiniMsgPack");
                MethodInfo build = pack == null ? null : AccessTools.Method(pack, "BuildTtsPayload");
                if (build == null)
                {
                    SotorLog.Info("Voice Acting compat: no request builder found for voice speeds (the mod not loaded, or changed).");
                    return;
                }
                new Harmony("sotor.voiceacting.speed").Patch(build, prefix: new HarmonyMethod(typeof(SotorVoiceActingCompat), nameof(SpeedPrefix)));
                SotorLog.Info($"Voice Acting compat: {VoiceSpeeds.Count} voice(s) played faster (Caliban 1.35, Sycorax 1.2; every other voice, Caliban's lucid one too, at the normal speed).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: the voice speeds could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void SpeedPrefix(string referenceId, ref double? speed)
        {
            try
            {
                if (speed.HasValue || string.IsNullOrEmpty(referenceId)) return;
                if (VoiceSpeeds.TryGetValue(referenceId, out double s)) speed = s;
            }
            catch
            {

            }
        }

        public static void ApplyPreferences(SotorMythicPathBehavior record)
        {
            GuardLateLines();
            SpeedUpVoices();
            try
            {
                Type owner = AccessTools.TypeByName(StoreOwnerType);
                if (owner == null)
                {
                    SotorLog.Info("Voice Acting compat: VoiceActingPatchRemake not loaded - nothing to do.");
                    return;
                }
                object store = AccessTools.Property(owner, "StickyStore")?.GetValue(null);
                MethodInfo get = store == null ? null : AccessTools.Method(store.GetType(), "Get", new[] { typeof(string) });
                MethodInfo set = store == null ? null : AccessTools.Method(store.GetType(), "Set", new[] { typeof(string), typeof(string) });
                if (get == null || set == null)
                {
                    SotorLog.Warn("Voice Acting compat: its voice store was not found; SOTOR's voices are not set.");
                    return;
                }
                foreach (var (character, voice) in System.Linq.Enumerable.Concat(Preferences, DynamicPreferences()))
                {
                    string flag = "voice_pref:" + character + ":" + voice + (Rounds.TryGetValue(character, out int round) ? ":" + round : "");
                    if (record != null && record.Get(flag) > 0) continue;

                    string key = character.StartsWith("alias:", StringComparison.Ordinal) ? character : "name:" + character;
                    string had = get.Invoke(store, new object[] { key }) as string;
                    bool changed = !string.Equals(had, voice, StringComparison.OrdinalIgnoreCase);
                    if (changed) set.Invoke(store, new object[] { key, voice });
                    record?.SetFlag(flag, true);
                    SotorLog.Info($"Voice Acting compat: {character} speaks with the voice {voice}"
                                  + (changed && !string.IsNullOrEmpty(had) ? $" (was {had})." : changed ? "." : " (already)."));
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: setting voices failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
            RestoreLineVoice("a session start");
        }

        public const string CalibanLucidVoice = "e2aca309f2cd450c9b7b0857b1f420cc";
        public const string CalibanVoice = "25093904fb22487ca7b67d89d5ed5174";

        private static string _lineKey, _lineWas;

        private static bool Store(out object store, out MethodInfo get, out MethodInfo set)
        {
            store = null;
            get = set = null;
            Type owner = AccessTools.TypeByName(StoreOwnerType);
            if (owner == null) return false;
            store = AccessTools.Property(owner, "StickyStore")?.GetValue(null);
            get = store == null ? null : AccessTools.Method(store.GetType(), "Get", new[] { typeof(string) });
            set = store == null ? null : AccessTools.Method(store.GetType(), "Set", new[] { typeof(string), typeof(string) });
            return get != null && set != null;
        }

        public static bool VoiceForThisLine(string characterId, string voice)
        {
            try
            {
                if (!Store(out object store, out MethodInfo get, out MethodInfo set)) return true;
                string key = "name:" + characterId;
                if (_lineKey == null)
                {
                    _lineKey = key;
                    _lineWas = get.Invoke(store, new object[] { key }) as string;
                }
                set.Invoke(store, new object[] { key, voice });
                SotorLog.Info($"Voice Acting compat: {characterId} speaks this line with {voice} (back to {_lineWas ?? "the mod's own"} after it).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: the line's voice failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        public static void RestoreLineVoice(string when)
        {
            try
            {
                if (!Store(out object store, out MethodInfo get, out MethodInfo set)) return;
                if (_lineKey != null)
                {

                    string back = _lineWas;
                    if (string.IsNullOrEmpty(back))
                        foreach (var (character, voice) in Preferences)
                            if ("name:" + character == _lineKey) back = voice;
                    if (!string.IsNullOrEmpty(back)) set.Invoke(store, new object[] { _lineKey, back });
                    SotorLog.Info($"Voice Acting compat: {_lineKey} back to {(_lineWas ?? "the mod's own")} ({when}).");
                    _lineKey = _lineWas = null;
                    return;
                }
                string caliban = "name:" + SotorMentorHeroes.CalibanId;
                string held = get.Invoke(store, new object[] { caliban }) as string;
                if (string.Equals(held, CalibanLucidVoice, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(held, "d70ce74a1f7c456c9d3aaa1e4d281a7d", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(held, "45945b824ac44365bac5e2f6fbf86ee4", StringComparison.OrdinalIgnoreCase))
                {
                    set.Invoke(store, new object[] { caliban, CalibanVoice });
                    SotorLog.Info($"Voice Acting compat: Caliban's lucid voice was left in the store; his own put back ({when}).");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Voice Acting compat: putting a line's voice back failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static bool LineVoiceSwapped => _lineKey != null;
    }
}
