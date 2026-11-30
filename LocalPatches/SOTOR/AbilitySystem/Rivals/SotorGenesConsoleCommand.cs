using System.Collections.Generic;
using System.Text;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace SOTOR.AbilitySystem.Rivals
{

    public static class SotorGenesConsoleCommand
    {
        private const int MaxMatches = 10;

        public static string Genes(List<string> args)
        {
            if (Campaign.Current == null) return "Load a campaign first.";

            string query = args != null ? string.Join(" ", args).Trim() : "";
            if (query.Length == 0)
            {
                return "usage: sotor.genes <hero name or id>   e.g. sotor.genes Kinvara\n"
                       + "Matches a whole name or id first, then any name containing the text.";
            }

            var matches = FindHeroes(query);
            if (matches.Count == 0) return $"No living or dead hero matches '{query}'.";

            SotorBloodlineMemo.Rebuild();

            var sb = new StringBuilder();
            int shown = 0;
            foreach (var hero in matches)
            {
                if (shown == MaxMatches)
                {
                    sb.AppendLine($"...and {matches.Count - MaxMatches} more. Use a fuller name or the id.");
                    break;
                }
                if (shown > 0) sb.AppendLine();
                Describe(hero, sb);
                shown++;
            }
            return sb.ToString().TrimEnd();
        }

        private static List<Hero> FindHeroes(string query)
        {
            var exact = new List<Hero>();
            var partial = new List<Hero>();
            string q = query.ToLowerInvariant();
            foreach (var hero in AllHeroes())
            {
                string name = hero.Name?.ToString() ?? "";
                string lname = name.ToLowerInvariant();
                if (hero.StringId == query || lname == q) exact.Add(hero);
                else if (lname.Contains(q)) partial.Add(hero);
            }
            return exact.Count > 0 ? exact : partial;
        }

        private static IEnumerable<Hero> AllHeroes()
        {
            foreach (var h in Hero.AllAliveHeroes) if (h != null) yield return h;
            foreach (var h in Hero.DeadOrDisabledHeroes) if (h != null) yield return h;
        }

        private static void Describe(Hero hero, StringBuilder sb)
        {
            var g = SotorBloodlineMemo.GenesOf(hero);
            string meaning = g.IsCaster ? "wizard gene"
                           : g.IsCarrier ? "carrier - not born a wizard, but can pass it on"
                           : "no magic gene";

            sb.Append(hero.Name).Append(" (").Append(hero.StringId).Append(")");
            if (!hero.IsAlive) sb.Append(" [dead]");
            sb.AppendLine();
            sb.Append("  Gene: ").Append(g).Append(" - ").AppendLine(meaning);

            bool founder = SotorRivalSeeder.IsGeneticFounder(hero) || (hero.Father == null && hero.Mother == null);
            if (SotorRivalOverrides.GenesPinnedCaster(hero))
            {

                sb.AppendLine("  Source: pinned as a wizard in sotor_overrides.xml, which makes them MM.");
            }
            else if (founder && hero.IsHumanPlayerCharacter)
            {
                sb.AppendLine("  Source: you are always MM, by rule.");
            }
            else if (founder)
            {
                sb.AppendLine("  Source: born before the campaign, so rolled from the seed.");
            }
            else
            {
                sb.Append("  Source: inherited. Father ").Append(ParentText(hero.Father))
                  .Append(", mother ").Append(ParentText(hero.Mother)).AppendLine(".");
            }

            bool isWizard = hero.IsAbilityUser();
            bool? casterPin = SotorRivalOverrides.FindLordPinAnyClan(hero)?.Caster;
            sb.Append("  Wizard now: ").Append(isWizard ? "yes" : "no");
            if (casterPin == true)
                sb.Append(" (pinned caster=\"true\" - the pin makes them MM, so their children inherit it)");
            else if (casterPin == false)
                sb.Append(" (pinned caster=\"false\" - barred from magic, but the gene is untouched and still passes on)");
            else if (isWizard && !g.IsCaster)
                sb.Append(" (learned or granted, not born to it - the gene is what children inherit)");
            sb.AppendLine();

            var me = Hero.MainHero;
            if (me != null && hero != me && hero.IsFemale != me.IsFemale)
            {
                float pMe = MShare(SotorBloodlineMemo.GenesOf(me));
                float pThem = MShare(g);
                float wizard = pMe * pThem;
                float none = (1f - pMe) * (1f - pThem);
                float carrier = 1f - wizard - none;
                sb.Append("  Children with you: ").Append(Pct(wizard)).Append(" wizard (MM), ")
                  .Append(Pct(carrier)).Append(" carrier (Mm), ").Append(Pct(none)).AppendLine(" no gene (mm).");
            }
        }

        private static float MShare(SotorGenotype g) => ((g.A ? 1 : 0) + (g.B ? 1 : 0)) / 2f;

        private static string Pct(float f) => ((int)System.Math.Round(f * 100f)) + "%";

        private static string ParentText(Hero parent)
        {
            if (parent == null) return "unknown (mm)";
            return $"{parent.Name} {SotorBloodlineMemo.GenesOf(parent)}";
        }
    }
}
