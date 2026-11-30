using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorTurnCheats
    {
        [CommandLineFunctionality.CommandLineArgumentFunction("turn_vampire", "sotor")]
        public static string TurnVampire(List<string> args)
        {
            string error = Find(args, "turn_vampire", out Hero hero);
            if (error != null) return error;
            var path = SotorMythicPathBehavior.Current;
            if (path == null) return "The mythic paths behaviour is not running in this campaign.";
            int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
            if (race <= 0) return "The vampire race did not load (is SOTOR_Mythic up to date?).";
            if (hero.CharacterObject.Race == race && path.Thralls.Contains(hero.StringId)) return hero.Name + " is already a vampire.";
            SotorBloodKissBehavior.MakeVampire(hero, path);
            return hero.CharacterObject.Race == race
                ? $"{hero.Name} ({hero.StringId}) is a vampire now (race {race}, a thrall). Look at them on the map or in a scene."
                : $"Turning {hero.Name} failed; see Logs/SOTOR/latest.txt.";
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("turn_skeleton", "sotor")]
        public static string TurnSkeleton(List<string> args)
        {
            string error = Find(args, "turn_skeleton", out Hero hero);
            if (error != null) return error;
            var lords = SotorUndeadLordsBehavior.Current;
            if (lords == null) return "The undead lords behaviour is not running in this campaign.";
            int race = SotorUndeadLordsBehavior.RaceIndex();
            if (race <= 0) return "The skeleton race did not load (is SOTOR_Mythic up to date?).";
            if (hero.CharacterObject.Race == race && SotorUndeadLordsBehavior.IsUndead(hero)) return hero.Name + " is already a skeleton.";
            return lords.CheatRaise(hero)
                ? $"{hero.Name} ({hero.StringId}) is a skeleton now (race {race}, recorded as undead). Look at them on the map or in a scene."
                : $"Raising {hero.Name} failed; see Logs/SOTOR/latest.txt.";
        }

        private static readonly (string Id, int Share)[] LordArmyMix =
        {
            ("sotor_vampire_spawn", 20),
            ("sotor_vampire_bloodsworn", 12),
            ("sotor_blood_knight", 8),
            ("sotor_skeleton_swordsman", 10),
            ("sotor_skeleton_spearman", 10),
            ("sotor_skeleton_guard", 10),
            ("sotor_skeleton_archer", 15),
            ("sotor_crypt_warrior", 5),
            ("sotor_crypt_guard", 5),
            ("sotor_crypt_archer", 5),
        };

        [CommandLineFunctionality.CommandLineArgumentFunction("lord_army", "sotor")]
        public static string LordArmy(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            var words = (args ?? new List<string>()).Where(w => !string.IsNullOrWhiteSpace(w)).ToList();
            int each = 0;
            if (words.Count > 1 && int.TryParse(words[words.Count - 1], out int n))
            {
                if (n < 1 || n > 1000) return "The number of troops must be 1 to 1000.";
                each = n;
                words.RemoveAt(words.Count - 1);
            }
            if (words.Count == 0) return "Usage: sotor.lord_army <lord name or id> [number], e.g. sotor.lord_army Rhagaea 100. "
                                         + "With no number the lord's party fills to its size limit. " + TurnedLordsList();

            string error = Find(words, "lord_army", out Hero hero);
            if (error != null) return error;
            MobileParty party = hero.PartyBelongedTo;
            if (hero.IsPrisoner) return hero.Name + " is a prisoner.";
            if (party == MobileParty.MainParty) return hero.Name + " is in your party; this is for a lord's own party.";
            if (party == null || party.LeaderHero != hero) return hero.Name + " does not lead a party of their own.";
            if (party.MapEvent != null) return hero.Name + " is in a battle; try again once it is over.";
            if (!party.IsLordParty || party.IsDisbanding) return hero.Name + " leads no war party (a caravan, or one disbanding).";
            int room = each > 0 ? each : party.Party.PartySizeLimit - party.MemberRoster.TotalManCount;
            if (room <= 0) return $"{hero.Name}'s party is already full ({party.MemberRoster.TotalManCount}/{party.Party.PartySizeLimit}). Add a number to go over the limit.";

            var mix = new List<(CharacterObject Troop, int Share)>();
            var missing = new List<string>();
            foreach (var (id, share) in LordArmyMix)
            {
                var troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                if (troop == null) missing.Add(id);
                else mix.Add((troop, share));
            }
            if (mix.Count == 0) return "None of the army's troops loaded: " + string.Join(", ", missing) + ".";
            int total = mix.Sum(m => m.Share);

            int added = 0, cumulative = 0;
            var given = new List<string>();
            foreach (var (troop, share) in mix)
            {
                int before = room * cumulative / total;
                cumulative += share;
                int count = room * cumulative / total - before;
                if (count <= 0) continue;
                party.MemberRoster.AddToCounts(troop, count);
                added += count;
                given.Add($"{count} {troop.Name}");
            }
            SotorLog.Info($"sotor.lord_army: {hero.Name} ({hero.StringId}) got {added} troops, party {party.MemberRoster.TotalManCount}/{party.Party.PartySizeLimit}.");
            string result = $"{hero.Name} got {added} troops ({party.MemberRoster.TotalManCount}/{party.Party.PartySizeLimit}): {string.Join(", ", given)}.";
            if (missing.Count > 0) result += " Not loaded: " + string.Join(", ", missing) + ".";
            return result;
        }

        private static string TurnedLordsList()
        {
            var path = SotorMythicPathBehavior.Current;
            if (path == null) return "";
            var names = path.Thralls.Distinct()
                .Select(id => Hero.FindFirst(h => h.StringId == id))
                .Where(h => h != null && h.IsAlive && h.PartyBelongedTo != null && h.PartyBelongedTo.LeaderHero == h && h.PartyBelongedTo != MobileParty.MainParty)
                .Select(h => $"{h.Name} ({h.StringId})")
                .ToList();
            return names.Count == 0 ? "None of the lords you turned leads a party right now." : "Lords you turned who lead a party: " + string.Join(", ", names) + ".";
        }

        private static string Find(List<string> args, string command, out Hero hero)
        {
            hero = null;
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            string query = args == null ? "" : string.Join(" ", args).Trim();
            if (query.Length == 0) return $"Usage: sotor.{command} <hero name or id>, e.g. sotor.{command} Rhagaea";

            List<Hero> alive = Hero.AllAliveHeroes.Where(h => h?.CharacterObject != null).ToList();
            List<Hero> matches = alive.Where(h => string.Equals(h.StringId, query, StringComparison.OrdinalIgnoreCase)
                                                  || string.Equals(h.Name?.ToString(), query, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0)
                matches = alive.Where(h => (h.Name?.ToString() ?? "").StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0)
                matches = alive.Where(h => (h.Name?.ToString() ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            if (matches.Count == 0) return $"No living hero called \"{query}\".";
            if (matches.Count > 1)
            {
                string list = string.Join(", ", matches.Take(8).Select(h => $"{h.Name} ({h.StringId}, {h.Clan?.Name?.ToString() ?? "no clan"})"));
                return $"{matches.Count} heroes match \"{query}\": {list}{(matches.Count > 8 ? ", ..." : "")}. Use the id in brackets.";
            }
            hero = matches[0];
            if (hero == Hero.MainHero) { hero = null; return "Not on yourself: the player's own turning goes through the story."; }
            if (hero.IsChild) { string name = hero.Name.ToString(); hero = null; return name + " is a child; the story never turns children."; }
            return null;
        }
    }
}
