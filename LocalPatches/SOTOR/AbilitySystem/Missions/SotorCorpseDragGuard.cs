using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SandBox.Missions.MissionLogics;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(CorpseDraggingMissionLogic), nameof(CorpseDraggingMissionLogic.OnAgentInteraction))]
    public static class SotorCorpseDragGuard
    {
        private static readonly HashSet<int> _logged = new HashSet<int>();
        private static Mission _loggedIn;

        public static bool Prefix(Agent userAgent, Agent agent)
        {
            string missing = null;
            try
            {
                if (agent == null || userAgent == null || !userAgent.IsPlayerControlled) return true;
                if (agent.State != AgentState.Killed && agent.State != AgentState.Unconscious) return true;
                if (Mission.Current?.MainAgent == null) missing = "no main agent";
                else if (userAgent.AgentVisuals == null) missing = "your visuals";
                else if (userAgent.AgentVisuals.GetSkeleton() == null) missing = "your skeleton";
                else if (agent.Equipment == null) missing = "its equipment";
                else if (agent.AgentVisuals == null) missing = "its visuals";
                else if (agent.AgentVisuals.GetEntity() == null) missing = "its entity";
                else return true;
            }
            catch (Exception ex)
            {
                missing = $"a check threw ({ex.GetType().Name})";
            }
            try
            {
                if (_loggedIn != Mission.Current) { _logged.Clear(); _loggedIn = Mission.Current; }
                if (_logged.Add(agent.Index))
                    SotorLog.Warn($"Corpse drag guard: {agent.Name} ({agent.Character?.StringId}, {agent.State}) not dragged: {missing}.");
            }
            catch { }
            return false;
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch]
    public static class SotorCorpseDragCatch
    {
        private static int _logs;
        private static Mission _logsIn;

        public static IEnumerable<MethodBase> TargetMethods()
        {
            Type t = typeof(CorpseDraggingMissionLogic);
            MethodBase set = AccessTools.Method(t, "SetDraggedCorpse");
            if (set != null) yield return set;
            yield return AccessTools.Method(t, nameof(CorpseDraggingMissionLogic.OnMissionTick));
            yield return AccessTools.Method(t, nameof(CorpseDraggingMissionLogic.OnFixedMissionTick));
        }

        public static Exception Finalizer(Exception __exception, CorpseDraggingMissionLogic __instance, MethodBase __originalMethod, object[] __args)
        {
            if (__exception == null) return null;
            Agent body = null;
            try { body = Field<Agent>(__instance, "_draggedCorpse"); } catch { }
            if (body == null && __originalMethod?.Name == "SetDraggedCorpse" && __args != null && __args.Length > 0) body = __args[0] as Agent;
            try
            {
                if (_logsIn != Mission.Current) { _logs = 0; _logsIn = Mission.Current; }
                if (_logs++ < 5)
                    SotorLog.Warn($"Corpse drag catch: native's {__originalMethod?.Name} threw {__exception.GetType().Name} on "
                                  + $"{(body != null ? body.Name + " (" + body.Character?.StringId + ")" : "no body")}; the body let go, no crash. "
                                  + $"Probe: {Probe(body)}. Trace: {Short(__exception)}");
            }
            catch { }
            LetGo(__instance);
            return null;
        }

        private static void LetGo(CorpseDraggingMissionLogic logic)
        {
            try
            {
                try { Field<SoundEvent>(logic, "_bodyDragSoundEvent")?.Stop(); } catch { }
                SetField(logic, "_bodyDragSoundEvent", null);
                SetField(logic, "_draggedCorpse", null);
                SetField(logic, "_draggedCorpseBoneIndex", (sbyte)-1);
                SetField(logic, "_startedPickingUpDraggedCorpse", false);
                SetField(logic, "_triggerBodyGrabSound", false);
                FieldInfo crouch = AccessTools.Field(typeof(CorpseDraggingMissionLogic), "_crouchStandEvent");
                if (crouch != null) crouch.SetValue(logic, Enum.ToObject(crouch.FieldType, 0));
                Agent me = Mission.Current?.MainAgent;
                if (me != null && me.IsActive())
                {
                    try { me.SetMaximumSpeedLimit(-1f, false); } catch { }
                    try { me.SetDraggingMode(false); } catch { }
                }
            }
            catch { }
        }

        private static string Probe(Agent a)
        {
            var parts = new List<string>();
            void Step(string name, Func<object> read)
            {
                try { object v = read(); parts.Add($"{name}={(v == null ? "NULL" : v.ToString())}"); }
                catch (Exception ex) { parts.Add($"{name} THREW {ex.GetType().Name}"); }
            }
            if (a == null) parts.Add("body=NULL");
            else
            {
                Step("state", () => a.State);
                Step("mission", () => a.Mission == null ? null : "ok");
                Step("offhand", () => a.GetOffhandWieldedItemIndex());
                Step("primary", () => a.GetPrimaryWieldedItemIndex());
                Step("equipment", () => a.Equipment == null ? null : "ok");
                Step("visuals", () => a.AgentVisuals == null ? null : "ok");
                Step("frame", () => a.AgentVisuals.GetGlobalFrame().origin);
                Step("entity", () => a.AgentVisuals.GetEntity() == null ? null : "ok");
                Step("bone", () => a.AgentVisuals.GetEntity().GetBoneEntitialFrameWithIndex(0).origin);
                Step("corpse", () => a.IsAddedAsCorpse());
                Step("ragdoll", () => a.AgentVisuals.GetCurrentRagdollState());
            }
            Agent me = Mission.Current?.MainAgent;
            if (me == null) parts.Add("main=NULL");
            else
            {
                Step("main.crouch", () => me.CrouchMode);
                Step("main.primary", () => me.GetPrimaryWieldedItemIndex());
                Step("main.flags", () => me.GetScriptedFlags());
                Step("main.visuals", () => me.AgentVisuals == null ? null : "ok");
            }
            return string.Join(", ", parts);
        }

        private static string Short(Exception ex)
        {
            string s = ex.StackTrace ?? "";
            s = s.Replace("\r", "").Replace("\n", " | ");
            return s.Length > 400 ? s.Substring(0, 400) : s;
        }

        private static T Field<T>(object o, string name) where T : class
            => AccessTools.Field(o.GetType(), name)?.GetValue(o) as T;

        private static void SetField(object o, string name, object v)
        {
            try { AccessTools.Field(o.GetType(), name)?.SetValue(o, v); } catch { }
        }
    }
}
