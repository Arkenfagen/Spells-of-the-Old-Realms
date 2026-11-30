using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;

namespace SOTOR.AbilitySystem
{

    public static class SotorPowers
    {
        public const string Conduit = SotorArcaneConduitHelper.AbilityId;
        public const string Champion = SotorNecromanticChampionHelper.AbilityId;
        public const string BlastOfAgony = "BlastOfAgony";
        public const string MistForm = "MistForm";

        public const string RedFury = "RedFury";

        public static readonly string[] All = { Conduit, Champion, BlastOfAgony, MistForm, RedFury };

        private static readonly List<string> Default = new List<string> { Conduit };

        public enum Block { None, NeedsNecromancy, PlayerOnly, NeedsLichdom, NeedsVampirism, NeedsSanctum, NeedsKnighthood }

        public static bool IsMythic(Hero hero) => IsLich(hero) || SotorRogueNecromancer.IsVisitingLich(hero?.CharacterObject)
                                                  || (hero != null && SotorMythicHooks.IsMythicHero(hero));

        public static bool IsLich(Hero hero) => SotorMythicHooks.IsLich(hero);
        public static bool IsVampire(Hero hero) => SotorMythicHooks.IsVampire(hero);

        public static int Slots(Hero hero) => IsMythic(hero) || HasVampireSlot(hero) ? 2 : 1;

        public static bool HasVampireSlot(Hero hero) => hero != null && IsVampire(hero) && SotorVampireUpgrades.GrandMaster(hero);

        public static bool IsVampirePower(string power) => power == MistForm || power == RedFury;

        public static bool IsQuestPower(string power) => power == BlastOfAgony || IsVampirePower(power);

        public static IEnumerable<string> Listed() => All.Where(p => SotorMythicHooks.Loaded || !IsQuestPower(p));

        public static IEnumerable<string> ListedFor(Hero hero) => Listed().Where(p => !IsQuestPower(p) || CanHold(hero, p));

        public static Block BlockFor(Hero hero, string power, Func<string, bool> knowsLore)
        {
            switch (power)
            {
                case Champion:

                    if (hero == null || Campaign.Current == null || hero != Hero.MainHero) return Block.PlayerOnly;
                    return knowsLore(SotorLores.LoreOfNecromancy) ? Block.None : Block.NeedsNecromancy;
                case BlastOfAgony:

                    if (SotorMythicHooks.HasBlastOfAgony(hero)) return Block.None;
                    return SotorMythicHooks.WalksAscension(hero) ? Block.NeedsSanctum : Block.NeedsLichdom;
                case MistForm:

                    return IsVampire(hero) && SotorMythicHooks.BloodFlag("bp_mist_given") ? Block.None : Block.NeedsVampirism;
                case RedFury:

                    return IsVampire(hero) && SotorMythicHooks.BloodFlag(SotorRedFury.FlagKey) ? Block.None : Block.NeedsKnighthood;
                default:
                    return Block.None;
            }
        }

        public static bool CanHold(Hero hero, string power)
        {
            if (hero == null) return false;
            var info = hero.GetExtendedInfo();
            return BlockFor(hero, power, lore => info != null && info.HasLore(lore)) == Block.None;
        }

        public static List<string> Stored(Hero hero)
        {
            return hero?.GetExtendedInfo()?.HeldPowers ?? Default;
        }

        public static bool Holds(Hero hero, string power)
        {
            if (hero == null) return false;
            return Within(hero, Stored(hero), p => CanHold(hero, p)).Contains(power);
        }

        public static bool HasBlastSlot(Hero hero, Func<string, bool> allowed) =>
            hero != null && IsLich(hero) && allowed(BlastOfAgony);

        public static List<string> Within(Hero hero, IEnumerable<string> chosen, Func<string, bool> allowed)
            => Within(chosen ?? new List<string>(), Slots(hero), allowed);

        public static void OnRisenLich(Hero hero)
        {
            if (hero == null || !CanHold(hero, BlastOfAgony)) return;
            var picks = new List<string> { BlastOfAgony };
            foreach (var p in Stored(hero)) if (p != BlastOfAgony && !picks.Contains(p)) picks.Add(p);
            Set(hero, Within(hero, picks, p => CanHold(hero, p)));
        }

        public static List<string> Within(IEnumerable<string> chosen, int slots, Func<string, bool> allowed)
        {
            var held = new List<string>();
            foreach (var p in chosen)
            {
                if (held.Count >= slots) break;
                if (p != null && !held.Contains(p) && allowed(p)) held.Add(p);
            }
            return held;
        }

        public static void Set(Hero hero, List<string> powers)
        {
            var info = hero?.GetExtendedInfo();
            if (info == null) return;
            info.HeldPowers = new List<string>(powers ?? new List<string>());
            SotorLog.Info($"Powers: {hero.Name} now holds [{string.Join(", ", info.HeldPowers)}].");
        }
    }
}
