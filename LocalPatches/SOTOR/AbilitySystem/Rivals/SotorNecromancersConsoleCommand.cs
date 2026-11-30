using System.Collections.Generic;
using System.Linq;
using System.Text;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Library;

namespace SOTOR.AbilitySystem.Rivals
{

    public static class SotorNecromancersConsoleCommand
    {
        private const int OtherHoldersShown = 5;

        public static string Necromancers(List<string> args)
        {
            if (Campaign.Current == null) return "Load a campaign first.";

            var necros = new List<Hero>();
            foreach (var hero in Hero.AllAliveHeroes)
            {
                if (hero == null || hero == Hero.MainHero) continue;
                var info = hero.GetExtendedInfo();
                if (info != null && info.HasLore(SotorLores.LoreOfNecromancy)) necros.Add(hero);
            }

            var sb = new StringBuilder();
            if (necros.Count == 0)
            {
                sb.AppendLine("No living hero holds Lore of Necromancy.");
            }
            else
            {
                sb.AppendLine($"{necros.Count} hero(es) hold Lore of Necromancy (most undead first):");
                foreach (var hero in necros.OrderByDescending(h => UndeadIn(h.PartyBelongedTo)))
                {
                    sb.AppendLine();
                    Describe(hero, sb);
                }
            }

            sb.AppendLine();
            WorldSummary(necros, sb);
            return sb.ToString().TrimEnd();
        }

        private static void Describe(Hero hero, StringBuilder sb)
        {
            var info = hero.GetExtendedInfo();
            int level = hero.Clan != null ? SotorRivalSeeder.HeroCasterLevel(hero, hero.Clan.Tier) : 0;

            sb.Append(hero.Name).Append(" (").Append(hero.StringId).Append(")");
            sb.Append(", ").Append(hero.Clan?.Name?.ToString() ?? "no clan");
            if (!hero.IsLord) sb.Append(", ").Append(hero.IsWanderer ? "wanderer" : "not a lord");
            if (level > 0) sb.Append(", caster L").Append(level);
            if (info != null && info.HasLore(SotorLores.DarkMagic)) sb.Append(", also Dark Magic");
            if (SotorRivalSeeder.IsHiddenMaster(hero)) sb.Append(SotorRivalReveal.IsRevealed(hero) ? " (revealed master)" : " (hidden master)");
            sb.AppendLine();

            var party = hero.PartyBelongedTo;
            if (hero.IsPrisoner)
            {
                sb.Append("  Party: none - a prisoner");
                if (hero.PartyBelongedToAsPrisoner != null) sb.Append(" of ").Append(hero.PartyBelongedToAsPrisoner.Name);
                sb.AppendLine(".");
            }
            else if (party == null)
            {
                sb.Append("  Party: none");
                if (hero.CurrentSettlement != null) sb.Append(" - in ").Append(hero.CurrentSettlement.Name);
                sb.AppendLine(".");
            }
            else
            {
                int men = party.MemberRoster.TotalManCount;
                int limit = party.Party.PartySizeLimit;
                sb.Append("  Party: ").Append(party.Name).Append(" - ").Append(men).Append('/').Append(limit).Append(" men");
                if (men > limit) sb.Append(" (OVER LIMIT)");
                if (party.LeaderHero != null && party.LeaderHero != hero) sb.Append(", riding with ").Append(party.LeaderHero.Name);
                if (party.Army != null) sb.Append(", in an army of ").Append(party.Army.TotalManCount);
                sb.AppendLine(".");

                int undead = UndeadIn(party);
                sb.Append("  Undead: ").Append(undead);
                if (undead > 0) sb.Append(" (").Append(Breakdown(party)).Append(")");
                sb.AppendLine(".");
            }

            int floor = SotorRivalSeeder.SkeletonFloor(hero);
            if (floor > 0)
            {
                sb.Append("  Refill on load: up to ").Append(floor).AppendLine(" Skeleton Warriors, Archers and Guards together.");
            }
            else
            {
                sb.AppendLine("  Refill on load: none (not a Necromancy-clan lord, or no party).");
            }

            if (SotorRaiseDeadBehavior.CanRaiseDead(hero))
            {
                float chance = SotorRaiseDeadBehavior.GetRaiseDeadChance(hero);
                sb.Append("  Raises the dead after battles: yes, ").Append((int)System.Math.Round(chance * 100f))
                  .Append("% per corpse, at most ").Append(SotorSettings.RivalRaiseDeadPartyCapPercent)
                  .AppendLine("% of party limit per battle.");
            }
            else
            {
                sb.AppendLine("  Raises the dead after battles: no (lacks Raise the Dead and Grave Call).");
            }
        }

        private static void WorldSummary(List<Hero> necros, StringBuilder sb)
        {
            int total = 0, parties = 0, inNecroParties = 0;
            var others = new List<KeyValuePair<MobileParty, int>>();
            foreach (var party in MobileParty.All)
            {
                if (party == null) continue;
                int n = UndeadIn(party);
                if (n <= 0) continue;
                total += n;
                parties++;
                bool necroLed = party.LeaderHero != null && necros.Contains(party.LeaderHero);
                if (necroLed) inNecroParties += n;
                else others.Add(new KeyValuePair<MobileParty, int>(party, n));
            }

            sb.Append("Undead in the world: ").Append(total).Append(" in ").Append(parties).Append(" part")
              .Append(parties == 1 ? "y" : "ies").Append(". Led by the necromancers above: ").Append(inNecroParties)
              .AppendLine(".");
            if (others.Count == 0) return;

            sb.Append("Other parties holding undead: ");
            sb.AppendLine(string.Join(", ", others.OrderByDescending(kv => kv.Value).Take(OtherHoldersShown)
                .Select(kv => $"{kv.Key.Name}{(kv.Key == MobileParty.MainParty ? " (you)" : "")} {kv.Value}")));
            if (others.Count > OtherHoldersShown) sb.Append("...and ").Append(others.Count - OtherHoldersShown).AppendLine(" more.");
        }

        private static int UndeadIn(MobileParty party)
        {
            if (party?.MemberRoster == null) return 0;
            int n = 0;
            foreach (var element in party.MemberRoster.GetTroopRoster())
            {
                if (element.Character != null && !element.Character.IsHero && SkeletonUpkeep.IsSkeletonChar(element.Character))
                    n += element.Number;
            }
            return n;
        }

        private static string Breakdown(MobileParty party)
        {
            return string.Join(", ", party.MemberRoster.GetTroopRoster()
                .Where(e => e.Character != null && !e.Character.IsHero && SkeletonUpkeep.IsSkeletonChar(e.Character) && e.Number > 0)
                .OrderByDescending(e => e.Number)
                .Select(e => $"{e.Character.Name} {e.Number}"));
        }
    }
}
