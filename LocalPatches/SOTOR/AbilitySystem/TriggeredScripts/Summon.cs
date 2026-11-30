using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.TriggeredScripts
{

    public class Summon : ITriggeredScript
    {
        public void OnTrigger(Vec3 position, Agent triggeredByAgent, IEnumerable<Agent> triggeredAgents, float duration, TriggeredEffectTemplate template, string originSpell)
        {

            if (AbilityMissionModeHelper.IsArenaOrTournamentMission(Mission.Current))
            {
                SotorLog.Info($"Summon '{originSpell}': BLOCKED — arena/tournament mission (unregistered agents crash the tournament controller).");
                return;
            }

            if (SotorMythicHooks.BansMagic(Mission.Current))
            {
                SotorLog.Info($"Summon '{originSpell}': BLOCKED, a Gravemoot round with no spells.");
                return;
            }

            if (triggeredByAgent == null || !triggeredByAgent.IsActive() || triggeredByAgent.Team == null)
            {
                return;
            }

            if (!triggeredByAgent.IsMainAgent && SotorMythicHooks.CastingHeld(triggeredByAgent))
            {
                SotorLog.Info($"Summon '{originSpell}': BLOCKED, {triggeredByAgent.Name} is held out of the fight now; nothing raised.");
                return;
            }
            if (template == null || string.IsNullOrWhiteSpace(template.TroopIdToSummon)
                || template.TroopIdToSummon.Equals("none", System.StringComparison.OrdinalIgnoreCase)
                || template.NumberToSummon <= 0)
            {
                return;
            }

            if (!IsSummonPointValid(position))
            {
                if (triggeredByAgent == Agent.Main)
                {
                    InformationManager.DisplayMessage(new InformationMessage(
                        SotorText.Rendered("sotor_summon_over_water",
                            "You cannot raise the dead over open water."), Colors.Red));
                }
                SotorLog.Info($"Summon '{originSpell}': BLOCKED — cast point {position} is off-navmesh (open water?); no skeletons spawned.");
                return;
            }

            int count = template.NumberToSummon;

            bool champion = template.StringID == SotorNecromanticChampionHelper.TriggeredEffectId;
            string troopId = champion
                ? SotorNecromanticChampionHelper.TroopFor(SotorNecromanticChampionHelper.PiecesFor(triggeredByAgent))
                : template.TroopIdToSummon;

            SummonHelper.Release(triggeredByAgent);
            if (!SummonHelper.HasRoomFor(count))
            {
                SotorLog.Info($"Summon '{originSpell}': BLOCKED - no room on the battlefield for {count} "
                              + $"({SummonHelper.GetAvailableSummonSlots()} free); nothing spawned.");
                return;
            }

            Vec3 at = position;
            for (int i = 0; i < count; i++)
            {

                var buildData = SummonHelper.GetAgentBuildData(triggeredByAgent, troopId);
                if (buildData == null)
                {
                    SotorLog.Warn($"Summon: troop '{troopId}' not found; aborting summon.");
                    return;
                }

                at = Mission.Current.GetRandomPositionAroundPoint(at, 0.1f, 0.6f, false);

                try
                {
                    Agent spawned = SummonHelper.SpawnAgent(buildData, at, withAnimation: true);
                    if (spawned != null)
                    {
                        SummonHelper.NoteSummoner(spawned, triggeredByAgent);
                        SotorSummonNavalGuardMissionLogic.EnqueueSummonedAgent(spawned);
                        if (champion)
                        {
                            SotorChampionMissionLogic.OnChampionSpawned(triggeredByAgent, spawned);
                        }
                    }
                }
                catch (Exception ex)
                {

                    SotorLog.Warn($"Summon: spawn {i + 1}/{count} of '{troopId}' failed ({ex.GetType().Name}): "
                                  + $"{ex.Message}; stopping this summon.");
                    break;
                }
            }

            try
            {
                SummonHelper.CountLiveSummons(triggeredByAgent, out int his, out int allAi);
                SotorLog.Info($"Summon '{originSpell}': {count} x {troopId} for {triggeredByAgent.Name}; his raised dead {his}, "
                              + $"AI-raised in all {allAi}, agents {Mission.Current.AllAgents.Count} "
                              + $"({SummonHelper.GetAvailableSummonSlots()} slots free).");
            }
            catch
            {

            }
        }

        private static bool IsSummonPointValid(Vec3 position)
        {
            try
            {
                var scene = Mission.Current?.Scene;
                if (scene == null)
                {
                    return false;
                }

                if (scene.GetNavigationMeshForPosition(position) != UIntPtr.Zero)
                {
                    return true;
                }

                Vec3 nudged = Mission.Current.GetRandomPositionAroundPoint(position, 0.05f, 5f, true);
                if (!nudged.IsValid || !nudged.IsNonZero)
                {
                    return false;
                }
                return scene.GetNavigationMeshForPosition(nudged) != UIntPtr.Zero;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Summon.IsSummonPointValid failed: {ex.Message}");
                return false;
            }
        }
    }
}
