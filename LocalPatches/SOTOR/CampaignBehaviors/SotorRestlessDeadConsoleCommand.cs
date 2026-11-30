using System;
using System.Collections.Generic;
using Helpers;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorRestlessDeadConsoleCommand
    {
        private const int DefaultSkeletons = 40;
        private const int MaxSkeletons = 200;

        private static readonly (string id, int weight, bool archer)[] Mix =
        {
            ("sotor_skeleton", 234, false),
            ("sotor_skeleton_swordsman", 81, false),
            ("sotor_skeleton_spearman", 57, false),
            ("sotor_skeleton_guard", 66, false),
            ("sotor_skeleton_warrior", 15, false),
            ("sotor_skeleton_archer", 110, true),
            ("sotor_crypt_guard", 47, false),
            ("sotor_crypt_warrior", 20, false),
            ("sotor_crypt_archer", 59, true),
            ("sotor_black_knight", 31, false),
            ("sotor_grave_guard_spearman", 50, false),
            ("sotor_grave_guard_warrior", 16, false),
            ("sotor_grave_guard_archer", 19, true),
            ("sotor_grave_guardian", 26, false),
            ("sotor_grave_guard_seneschal", 9, false),
            ("sotor_grave_marksman", 4, true),
            ("sotor_hell_knight", 6, false),
        };

        internal static TroopRoster AverageDead(int count, bool archers)
        {
            TroopRoster troops = TroopRoster.CreateDummyTroopRoster();
            var lines = new List<(CharacterObject troop, int weight)>();
            int weightSum = 0;
            foreach (var m in Mix)
            {
                if (!archers && m.archer) continue;
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(m.id);
                if (troop == null) continue;
                lines.Add((troop, m.weight));
                weightSum += m.weight;
            }
            if (count <= 0 || weightSum <= 0) return troops;
            var shares = new List<(CharacterObject troop, int n, double rest)>();
            int given = 0;
            foreach (var l in lines)
            {
                double exact = (double)count * l.weight / weightSum;
                int n = (int)Math.Floor(exact);
                shares.Add((l.troop, n, exact - n));
                given += n;
            }
            shares.Sort((a, b) => b.rest.CompareTo(a.rest));
            for (int i = 0; i < shares.Count; i++)
            {
                int n = shares[i].n + (i < count - given ? 1 : 0);
                if (n > 0) troops.AddToCounts(shares[i].troop, n);
            }
            return troops;
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("spawn_rogue_necromancer", "sotor")]
        public static string SpawnRogueNecromancer(List<string> args)
        {
            return Spawn(args, withNecromancer: true, "sotor.spawn_rogue_necromancer");
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("spawn_restless_dead", "sotor")]
        public static string SpawnRestlessDead(List<string> args)
        {
            return Spawn(args, withNecromancer: false, "sotor.spawn_restless_dead");
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("make_barrow", "sotor")]
        public static string MakeCrypt(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null || MobileParty.MainParty == null) return "Load a campaign first.";
            var crypts = SotorRestlessCryptBehavior.Current;
            if (crypts == null) return "The crypt behaviour is not running in this campaign.";
            string which = args == null || args.Count == 0 ? null : string.Join(" ", args);
            return crypts.MakeCryptNearPlayer(which);
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("list_barrows", "sotor")]
        public static string ListCrypts(List<string> args)
        {
            if (Campaign.Current == null) return "Load a campaign first.";
            var crypts = SotorRestlessCryptBehavior.Current;
            return crypts == null ? "The crypt behaviour is not running in this campaign." : crypts.ListForConsole();
        }

        private static string Spawn(List<string> args, bool withNecromancer, string command)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null || MobileParty.MainParty == null) return "Load a campaign first.";
            if (MobileParty.MainParty.IsCurrentlyAtSea) return "Not at sea: the dead walk on land.";

            int count = DefaultSkeletons;
            bool archers = true;
            foreach (string a in args)
            {
                if (string.Equals(a, "noarchers", StringComparison.OrdinalIgnoreCase)) archers = false;
                else if (int.TryParse(a, out int n)) count = Math.Max(0, Math.Min(MaxSkeletons, n));
                else return $"usage: {command} [skeletons 0-200] [noarchers]";
            }

            CharacterObject necromancer = SotorRogueNecromancer.Troop;
            if (withNecromancer && necromancer == null) return "Troop sotor_rogue_necromancer is not loaded.";

            CampaignVec2 near = MobileParty.MainParty.Position;
            Settlement home = SettlementHelper.FindNearestSettlementToPoint(in near, s => s.IsVillage);
            if (home == null) return "No village anywhere to attach the band to.";
            CampaignVec2 spot = NavigationHelper.FindReachablePointAroundPosition(near, MobileParty.NavigationType.Default, 3f);

            TroopRoster troops = AverageDead(count, archers);
            int total = troops.TotalManCount;
            if (withNecromancer) troops.AddToCounts(necromancer, 1, true);
            if (troops.TotalManCount == 0) return "Nothing to spawn: ask for at least a few skeletons.";

            MobileParty band = SotorRestlessDeadBehavior.CreateBand(home, spot, troops, 200);
            if (band == null) return "No Restless Dead or deserter clan in this campaign.";
            band.Aggressiveness = 1f;
            string who = withNecromancer ? "Rogue Necromancer + " : "";
            SotorLog.Info($"Console: spawned {band.StringId} ({who}{total} skeletons, archers={archers}) near the player.");
            return $"Spawned '{band.Name}' next to you: {(withNecromancer ? "1 Rogue Necromancer and " : "")}{total} skeletons"
                   + $"{(archers ? "" : ", no archers")}.";
        }
    }
}
