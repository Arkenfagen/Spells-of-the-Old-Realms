using System;
using System.Reflection;
using HarmonyLib;
using SOTOR.AbilitySystem.TriggeredScripts;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorStealthSummonPatch
    {
        private static bool _tried;

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Type logic = AccessTools.TypeByName("SandBox.Missions.MissionLogics.StealthAreaMissionLogic");
            Type usePoint = AccessTools.TypeByName("SandBox.Objects.Usables.StealthAreaUsePoint");
            Hook(harmony, logic, "OnAgentRemoved", nameof(CreditSummonKillPrefix), "a sentry killed by your summon counts as yours");
            Hook(harmony, usePoint, "IsInCombat", nameof(IgnoreOwnSummonsPrefix), "the signal point ignores your own summons");

            Hook(harmony, logic, "IsInCombat", nameof(IgnoreOwnSummonsPrefix), "calling your troops ignores your own summons", optional: true);

            Type hideout = AccessTools.TypeByName("SandBox.Missions.MissionLogics.Hideout.HideoutMissionController");
            _defenderPosts = hideout == null ? null : AccessTools.Field(hideout, "_defenderAgentObjects");
            if (_defenderPosts != null)
                Hook(harmony, hideout, "OnAgentAlarmedStateChanged", nameof(UnlistedDefenderPrefix), "a defender's summon alarmed in a hideout skips native's post lookup");
        }

        private static FieldInfo _defenderPosts;

        private static bool UnlistedDefenderPrefix(object __instance, Agent agent)
        {
            try
            {
                if (agent == null || _defenderPosts == null) return true;
                if (!(_defenderPosts.GetValue(__instance) is System.Collections.IDictionary posts)) return true;
                return posts.Contains(agent);
            }
            catch
            {
                return true;
            }
        }

        private static void Hook(Harmony harmony, Type type, string method, string prefix, string what, bool optional = false)
        {
            try
            {
                MethodInfo target = type == null ? null : AccessTools.Method(type, method);
                if (target == null)
                {
                    if (!optional) SotorLog.Warn($"Stealth summons: {type?.Name ?? "stealth type"}.{method} not found - native's rule stands ({what}).");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(SotorStealthSummonPatch).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info($"Stealth summons: hooked {type.Name}.{method} ({what}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Stealth summons: hooking {type?.Name}.{method} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool IsPlayersSummon(Agent agent)
        {
            Agent main = Agent.Main;
            return main != null && agent != null && agent != main && SummonHelper.IsSummonOf(agent, main);
        }

        private static void CreditSummonKillPrefix(Agent affectedAgent, ref Agent affectorAgent)
        {
            try
            {
                if (affectorAgent == null || affectorAgent.IsMainAgent || !IsPlayersSummon(affectorAgent)) return;
                SotorLog.Info($"Stealth summons: {affectorAgent.Name} killed {affectedAgent?.Name}; counted as yours for the sneak.");
                affectorAgent = Agent.Main;
            }
            catch
            {

            }
        }

        private static bool IgnoreOwnSummonsPrefix(ref bool __result)
        {
            try
            {
                Mission mission = Mission.Current;
                if (mission == null) return true;
                var alarmed = (Agent.AIStateFlag)3;
                bool inCombat = false;
                foreach (Agent agent in mission.AllAgents)
                {
                    if (agent == null || !agent.IsActive() || (agent.AIStateFlags & alarmed) != alarmed) continue;
                    if (IsPlayersSummon(agent) || IsPlayersSummon(agent.RiderAgent)) continue;
                    inCombat = true;
                    break;
                }
                __result = inCombat;
                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
