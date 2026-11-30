using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SandBox.Missions.MissionLogics.Hideout;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorHunterHideoutPatches
    {
        private static bool _done;
        private static readonly HashSet<MethodBase> _lootHooked = new HashSet<MethodBase>();

        public static void EnsureEarly()
        {
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            const string name = "GetMaxSupportedNumberOfLootersForClan";
            var postfix = new HarmonyMethod(typeof(SotorHunterHideoutPatches), nameof(NoRoamingPostfix));
            var targets = new List<MethodInfo> { AccessTools.Method(typeof(DefaultBanditDensityModel), name) };
            object installed = Campaign.Current?.Models?.BanditDensityModel;
            if (installed != null)
            {
                MethodInfo own = installed.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(Clan) }, null);
                if (own != null) targets.Add(own);
            }
            foreach (MethodInfo m in targets)
            {
                if (m == null || m.IsAbstract || !_lootHooked.Add(m)) continue;
                try
                {
                    harmony.Patch(m, postfix: postfix);
                    SotorLog.Info($"Hunter hideout: hooked {m.DeclaringType?.Name}.{name} (no Silver Hammer bands roam).");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Hunter hideout: could not hook {m.DeclaringType?.Name}.{name} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        public static void Ensure()
        {
            EnsureEarly();
            if (_done) return;
            _done = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Hook(harmony, typeof(CampaignMission), "OpenHideoutBattleMission", nameof(ScenePrefix), null);
            Hook(harmony, typeof(HideoutCampaignBehavior), "game_menu_hideout_place_on_init", null, nameof(MenuPostfix));
            Hook(harmony, typeof(HideoutCampaignBehavior), "ArrangeHideoutTroopCountsForMission", nameof(ArrangePrefix), null);
            Hook(harmony, typeof(HideoutMissionController), "SelectBossAgent", null, nameof(BossPostfix));
            Hook(harmony, typeof(HideoutMissionController), "OnAgentRemoved", null, nameof(AgentRemovedPostfix));
            Hook(harmony, typeof(HideoutAmbushMissionController), "OnAgentRemoved", null, nameof(AgentRemovedPostfix));
            Hook(harmony, typeof(HideoutMissionController), "OnAgentAlarmedStateChanged", null, nameof(AlarmPostfix));
            Hook(harmony, typeof(HideoutAmbushMissionController), "OnAgentAlarmedStateChanged", null, nameof(AlarmPostfix));
            HookFirstWave(harmony);
        }

        internal const int FirstWave = 75, BossWave = 30;
        private static readonly HashSet<MethodBase> _firstWaveHooked = new HashSet<MethodBase>();

        private static void HookFirstWave(Harmony harmony)
        {
            const string name = "NumberOfMaximumTroopCountForFirstFightInHideout";
            var postfix = new HarmonyMethod(typeof(SotorHunterHideoutPatches), nameof(FirstWavePostfix));
            var targets = new List<MethodInfo> { AccessTools.PropertyGetter(typeof(DefaultBanditDensityModel), name) };
            object installed = Campaign.Current?.Models?.BanditDensityModel;
            if (installed != null) targets.Add(AccessTools.PropertyGetter(installed.GetType(), name));
            foreach (MethodInfo m in targets)
            {
                if (m == null || m.IsAbstract || !_firstWaveHooked.Add(m)) continue;
                try
                {
                    harmony.Patch(m, postfix: postfix);
                    SotorLog.Info($"Hunter hideout: hooked {m.DeclaringType?.Name}.{name} (first wave {FirstWave}).");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Hunter hideout: could not hook {m.DeclaringType?.Name}.{name} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        internal static bool HunterFightNow
        {
            get
            {
                try { return SotorHunterHideout.IsHeld(SotorRestlessCryptBehavior.FightSettlement()); }
                catch { return false; }
            }
        }

        private static void FirstWavePostfix(ref int __result)
        {
            if (HunterFightNow) __result = FirstWave;
        }

        private static void Hook(Harmony harmony, Type type, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo original = AccessTools.DeclaredMethod(type, method) ?? AccessTools.Method(type, method);
                if (original == null)
                {
                    SotorLog.Warn($"Hunter hideout: {type.Name}.{method} not found - that hook is off.");
                    return;
                }
                harmony.Patch(original,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(SotorHunterHideoutPatches), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(SotorHunterHideoutPatches), postfix));
                SotorLog.Info($"Hunter hideout: hooked {type.Name}.{method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: could not hook {type.Name}.{method} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void NoRoamingPostfix(object[] __args, ref int __result)
        {
            try
            {
                if (__args != null && __args.Length > 0 && __args[0] is Clan clan && clan.StringId == SotorHunterHideout.ClanId) __result = 0;
            }
            catch
            {

            }
        }

        private static void ScenePrefix(ref string scene)
        {
            try
            {
                Settlement s = SotorRestlessCryptBehavior.FightSettlement();
                if (!SotorHunterHideout.IsHeld(s)) return;

                if (!SotorHunterHideout.UsesAssaultScene(s))
                {
                    if (SotorHunterHideout.UsesRuinScene(s) && SotorHunterHideout.RuinSceneShipped())
                    {
                        SotorLog.Info($"Hunter hideout: the raid on {s.StringId} uses the ruined castle {SotorHunterHideout.RuinScene} (was {scene}).");
                        scene = SotorHunterHideout.RuinScene;
                        return;
                    }
                    SotorLog.Info($"Hunter hideout: the raid on {s.StringId} keeps its own scene {scene}.");
                    return;
                }
                if (!SotorHunterHideout.AssaultSceneShipped())
                {
                    SotorLog.Warn($"Hunter hideout: {SotorHunterHideout.AssaultScene} is not in SOTOR's SceneObj; the hideout's own scene {scene} is used.");
                    return;
                }
                SotorLog.Info($"Hunter hideout: the assault on {s.StringId} uses {SotorHunterHideout.AssaultScene} (was {scene}).");
                scene = SotorHunterHideout.AssaultScene;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: scene choice failed ({ex.GetType().Name}): {ex.Message}; the hideout's own scene is used.");
            }
        }

        private static void MenuPostfix()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                if (!SotorHunterHideout.IsHeld(s)) return;
                var description = SotorText.GetObject("sotor_vp2_hh_description");
                GameTexts.SetVariable("HIDEOUT_DESCRIPTION", description);
                int men = 0;
                foreach (MobileParty party in s.Parties) men += party.MemberRoster.TotalManCount - party.MemberRoster.TotalWounded;
                bool hidden = s.Hideout != null && !s.Hideout.NextPossibleAttackTime.IsPast;
                if (!hidden && men > 0 && Hero.MainHero.IsWounded) return;
                var text = SotorText.GetObject(hidden ? "sotor_vp2_hh_text_hidden" : men > 0 ? "sotor_vp2_hh_text_guarded" : "sotor_vp2_hh_text_empty");
                text.SetTextVariable("HIDEOUT_DESCRIPTION", description);
                GameTexts.SetVariable("HIDEOUT_TEXT", text);
            }
            catch
            {

            }
        }

        private static bool ArrangePrefix()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                if (!SotorHunterHideout.IsHeld(s)) return true;
                string report = SotorHunterHideout.EnsureGarrison(s);
                SotorLog.Info($"Hunter hideout: before the fight at {s.StringId}: {report}; native's trim skipped.");
                return false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: could not ready the garrison ({ex.GetType().Name}): {ex.Message}; native's trim runs.");
                return true;
            }
        }

        private static void BossPostfix(ref Agent __result)
        {
            try
            {
                if (!SotorHunterHideout.IsHeld(SotorRestlessCryptBehavior.FightSettlement())) return;
                if (__result?.Character?.StringId == SotorHunterHideout.InquisitorId) return;
                Mission m = Mission.Current;
                if (m?.PlayerEnemyTeam == null) return;
                foreach (Agent a in m.PlayerEnemyTeam.ActiveAgents)
                {
                    if (a.IsHuman && a.Character?.StringId == SotorHunterHideout.InquisitorId)
                    {
                        SotorLog.Info($"Hunter hideout: the Inquisitor is the boss (native picked {__result?.Character?.StringId ?? "nobody"}).");
                        __result = a;
                        return;
                    }
                }
                SotorLog.Warn($"Hunter hideout: no Inquisitor in the boss wave; native's boss {__result?.Character?.StringId ?? "none"} stands.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: boss pick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void AgentRemovedPostfix(Agent affectedAgent, AgentState agentState)
        {
            try
            {
                if (affectedAgent == null || affectedAgent.Character?.StringId != SotorHunterHideout.InquisitorId) return;
                if (agentState != AgentState.Killed && agentState != AgentState.Unconscious) return;
                if (!SotorHunterHideout.IsHeld(SotorRestlessCryptBehavior.FightSettlement())) return;
                SotorHunterHideout.OnInquisitorDown(affectedAgent);
            }
            catch
            {

            }
        }

        private static void AlarmPostfix(Agent agent, Agent.AIStateFlag flag)
        {
            try
            {
                if (agent == null || (flag & Agent.AIStateFlag.Alarmed) != Agent.AIStateFlag.Alarmed) return;
                Mission m = Mission.Current;
                if (m == null || agent.Team == null || agent.Team != m.PlayerEnemyTeam) return;
                if (!SotorHunterHideout.IsHeld(SotorRestlessCryptBehavior.FightSettlement())) return;
                SotorHunterHideout.OnGuardAlarmed(agent);
            }
            catch
            {

            }
        }
    }
}
