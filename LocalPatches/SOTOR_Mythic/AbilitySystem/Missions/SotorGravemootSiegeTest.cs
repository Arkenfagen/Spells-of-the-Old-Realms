using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public static class SotorGravemootSiegeTest
    {

        private static readonly HashSet<string> GravemootScenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            SotorGravemootMarket.SceneId, SotorGravemootPreview.SceneId,
        };

        internal static bool InGravemoot(Mission mission) => mission?.SceneName != null && GravemootScenes.Contains(mission.SceneName);
    }

    public static class SotorGravemootSiegeTestCommand
    {
        private const int Most = 400;
        private const string Usage = "Usage: sotor.siege_test <attackers> <defenders>, e.g. sotor.siege_test 60 40.";

        [CommandLineFunctionality.CommandLineArgumentFunction("siege_test", "sotor")]
        public static string SiegeTest(List<string> args)
        {
            int attackers = SotorGravemootSiege.DefaultAttackers, defenders = SotorGravemootSiege.DefaultDefenders;
            if (args != null && args.Count > 0 && !int.TryParse(args[0], out attackers)) return Usage;
            if (args != null && args.Count > 1 && !int.TryParse(args[1], out defenders)) return Usage;
            attackers = Math.Max(1, Math.Min(Most, attackers));
            defenders = Math.Max(1, Math.Min(Most, defenders));
            string started = SotorGravemootRoundCommands.Start(1, new SotorGravemootSiege(attackers, defenders));
            return started.StartsWith("Gravemoot round", StringComparison.Ordinal)
                ? $"Siege: {attackers} attackers (you among them) against {defenders} defenders in {SotorGravemootPreview.SceneId}. Tab to leave."
                : started;
        }
    }
}
