using System;
using System.Collections.Generic;
using System.Xml.Linq;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SkeletonVoice
    {

        public const string SkeletonCultureId = "sotor_skeleton";

        private const string BoneRattleSound = "sotor_skeleton_bonerattle";

        public static bool IsSkeleton(Agent agent)
        {
            var culture = agent?.Character?.Culture;
            return culture != null && culture.StringId == SkeletonCultureId;
        }

        public static void PlayRattle(Agent agent)
        {
            if (agent == null || Mission.Current == null) return;
            int eventId = SoundEvent.GetEventIdFromString(BoneRattleSound);
            if (eventId >= 0)
            {
                Mission.Current.MakeSound(eventId, agent.Position, false, true, agent.Index, -1);
            }
        }

        private static readonly List<KeyValuePair<Agent, float>> _pendingRattles = new List<KeyValuePair<Agent, float>>();

        public static void QueueRattle(Agent agent, float delay)
        {
            if (agent == null || Mission.Current == null) return;
            _pendingRattles.Add(new KeyValuePair<Agent, float>(agent, Mission.Current.CurrentTime + Math.Max(0f, delay)));
        }

        public static void TickPendingRattles()
        {
            if (_pendingRattles.Count == 0 || Mission.Current == null) return;
            float now = Mission.Current.CurrentTime;
            for (int i = _pendingRattles.Count - 1; i >= 0; i--)
            {
                if (_pendingRattles[i].Value > now) continue;
                Agent agent = _pendingRattles[i].Key;
                _pendingRattles.RemoveAt(i);
                if (agent != null && agent.IsActive()) PlayRattle(agent);
            }
        }

        public static void ClearPendingRattles() => _pendingRattles.Clear();

        public const string VoiceDefinitionName = "sotor_skeleton";

        private static int _voiceIndex = int.MinValue;

        public static int VoiceIndex
        {
            get
            {
                if (_voiceIndex != int.MinValue) return _voiceIndex;
                _voiceIndex = -1;
                try
                {
                    var build = AccessTools.Method(typeof(TaleWorlds.MountAndBlade.Module), "CreateProcessedVoiceDefinitionsXMLForNative");
                    var xml = build?.Invoke(null, null) as string;
                    if (string.IsNullOrEmpty(xml))
                    {
                        SotorLog.Warn("[SKELVOICE] merged voice XML unavailable - skeleton engine voices muted.");
                        return _voiceIndex;
                    }
                    int found = -1, total = 0;
                    var xmlHuman = new List<int>();
                    foreach (var def in XDocument.Parse(xml).Descendants("voice_definition"))
                    {
                        if (found < 0 && (string)def.Attribute("name") == VoiceDefinitionName) found = total;
                        if ((string)def.Attribute("sound_and_collision_info_class") == "human") xmlHuman.Add(total);
                        total++;
                    }
                    int count = SkinVoiceManager.GetVoiceDefinitionCountWithMonsterSoundAndCollisionInfoClassName("human");
                    var engineHuman = new int[Math.Max(count, 0)];
                    if (count > 0) SkinVoiceManager.GetVoiceDefinitionListWithMonsterSoundAndCollisionInfoClassName("human", engineHuman);
                    var sortedEngine = new List<int>(engineHuman);
                    sortedEngine.Sort();
                    bool sameNumbering = sortedEngine.Count == xmlHuman.Count;
                    for (int i = 0; sameNumbering && i < xmlHuman.Count; i++) sameNumbering = sortedEngine[i] == xmlHuman[i];
                    bool ok = found >= 0 && sameNumbering && xmlHuman.Contains(found);
                    SotorLog.Info($"[SKELVOICE] '{VoiceDefinitionName}' at {found} of {total}; xml human [{string.Join(",", xmlHuman)}]; engine human [{string.Join(",", engineHuman)}]; ok={ok}");
                    if (ok) _voiceIndex = found;
                    else SotorLog.Warn("[SKELVOICE] rattle voice not confirmed - skeleton engine voices muted instead.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"[SKELVOICE] lookup failed ({ex.Message}) - skeleton engine voices muted.");
                }
                return _voiceIndex;
            }
        }

    }

    public class SotorSkeletonVoiceMissionLogic : MissionLogic
    {

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            SkeletonVoice.ClearPendingRattles();
            _ = SkeletonVoice.VoiceIndex;
        }

        public override void OnMissionTick(float dt)
        {
            SkeletonVoice.TickPendingRattles();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            SkeletonVoice.ClearPendingRattles();
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            try
            {
                if (agent == null || !agent.IsHuman) return;

                bool undeadRace = SotorMythicHooks.HasSkeletonRace(agent);
                if (undeadRace && agent.Character != null && agent.Character == Game.Current?.PlayerTroop) return;
                if (!undeadRace && !SkeletonVoice.IsSkeleton(agent)) return;
                var visuals = agent.AgentVisuals;
                if (visuals == null) return;

                visuals.SetVoiceDefinitionIndex(SkeletonVoice.VoiceIndex, 0.5f);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"[SKELVOICE] OnAgentBuild failed: {ex.Message}");
            }
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(Agent), nameof(Agent.MakeVoice))]
    public static class SotorSkeletonVoicePatch
    {

        private static bool Prefix(Agent __instance, SkinVoiceManager.SkinVoiceType voiceType)
        {
            try
            {

                if (!SkeletonVoice.IsSkeleton(__instance))
                {
                    return true;
                }

                SkeletonVoice.PlayRattle(__instance);
                return false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonVoicePatch failed: {ex.Message}");
                return true;
            }
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(Agent), nameof(Agent.YellAfterDelay))]
    public static class SotorSkeletonYellPatch
    {
        private static bool Prefix(Agent __instance, float delayTimeInSecond)
        {
            try
            {
                if (!SkeletonVoice.IsSkeleton(__instance)) return true;
                SkeletonVoice.QueueRattle(__instance, delayTimeInSecond);
                return false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonYellPatch failed: {ex.Message}");
                return true;
            }
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(Agent), "HandleBlowAux")]
    public static class SotorSkeletonPainPatch
    {
        private static void Prefix(Agent __instance)
        {
            try
            {
                if (SkeletonVoice.VoiceIndex < 0 && SkeletonVoice.IsSkeleton(__instance)) SkeletonVoice.PlayRattle(__instance);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonPainPatch failed: {ex.Message}");
            }
        }
    }
}
