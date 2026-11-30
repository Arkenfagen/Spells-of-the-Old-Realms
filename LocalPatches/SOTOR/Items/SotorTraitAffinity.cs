using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Rivals;
using TaleWorlds.Core;

namespace SOTOR.Items
{

    public static class SotorTraitAffinity
    {
        [Flags]
        public enum Theme
        {
            None = 0,
            Caster = 1 << 0,
            Ward = 1 << 1,
            Melee = 1 << 2,
            Ranged = 1 << 3,
            Fire = 1 << 4,
            Frost = 1 << 5,
            Lightning = 1 << 6,
            Holy = 1 << 7,
            Undeath = 1 << 8,
            Vitality = 1 << 9,
            Mobility = 1 << 10,
            Arcane = 1 << 11,
        }

        public enum Family
        {
            Neutral,
            Fire,
            Heavens,
            Light,
            Life,
            Beasts,
            Metal,
            Death,
            Necromancy,
            Dark,
            High,
            Faith,
            Runes,
            Wildwood,
        }

        private static readonly string[][] Opposed =
        {
            new[] { "emp_enchant_chamon_feathers_lead", "emp_enchant_chamon_lead_feathers" },
        };

        private static readonly Dictionary<string, Theme> _themes = new Dictionary<string, Theme>();
        private static readonly Dictionary<string, Family> _families = new Dictionary<string, Family>();

        public static Family FamilyOf(SotorItemTrait t)
        {
            if (t == null) return Family.Neutral;
            if (_families.TryGetValue(t.ItemTraitStringId, out var f)) return f;
            f = ComputeFamily(t);
            _families[t.ItemTraitStringId] = f;
            return f;
        }

        private static Family ComputeFamily(SotorItemTrait t)
        {
            switch (t.RequiredLore ?? "")
            {
                case SotorLores.LoreOfFire: return Family.Fire;
                case SotorLores.LoreOfHeavens: return Family.Heavens;
                case SotorLores.LoreOfLight: return Family.Light;
                case SotorLores.LoreOfLife: return Family.Life;
                case SotorLores.LoreOfBeasts: return Family.Beasts;
                case SotorLores.LoreOfMetal: return Family.Metal;
                case SotorLores.LoreOfDeath: return Family.Death;
                case SotorLores.LoreOfNecromancy: return Family.Necromancy;
                case SotorLores.DarkMagic: return Family.Dark;
                case SotorLores.HighMagic: return Family.High;
            }
            string id = t.ItemTraitStringId ?? "";
            if (id.StartsWith("lesser_loot", StringComparison.Ordinal)) return Family.Neutral;
            switch (t.Tradition ?? "")
            {
                case "Sigmar":
                case "Ulric":
                case "Shallya":
                case "Lady":
                    return Family.Faith;
                case "Dwarf":
                    return Family.Runes;
                case "Elf":
                case "Eonir":
                    return Family.Wildwood;
                case "Vampire":
                    return Family.Dark;
            }
            if (id.StartsWith("dw_", StringComparison.Ordinal)) return Family.Runes;
            if (id.StartsWith("we_", StringComparison.Ordinal) || id.StartsWith("eo_", StringComparison.Ordinal)
                || id.StartsWith("asrai_", StringComparison.Ordinal)) return Family.Wildwood;
            if (id.StartsWith("emp_blessing", StringComparison.Ordinal) || id.StartsWith("bret_blessing", StringComparison.Ordinal))
                return Family.Faith;
            return Family.Neutral;
        }

        public static Theme ThemesOf(SotorItemTrait t)
        {
            if (t == null) return Theme.None;
            if (_themes.TryGetValue(t.ItemTraitStringId, out var th)) return th;
            th = ComputeThemes(t);
            _themes[t.ItemTraitStringId] = th;
            return th;
        }

        private static Theme ComputeThemes(SotorItemTrait t)
        {
            Theme th = Theme.None;
            var kind = t.ValidItemType;
            bool weapon = kind == SotorItemTraitItemType.Weapon;
            bool ranged = kind == SotorItemTraitItemType.Ranged || kind == SotorItemTraitItemType.Ammo
                          || kind == SotorItemTraitItemType.Thrown;

            var stat = t.StatsTuple?.StatType ?? SotorItemTraitStatType.Invalid;
            switch (stat)
            {
                case SotorItemTraitStatType.WindsOfMagicMax:
                case SotorItemTraitStatType.WindsOfMagicRegen:
                case SotorItemTraitStatType.SpellRadius:
                case SotorItemTraitStatType.CustomResourceGain:
                    th |= Theme.Caster;
                    break;
                case SotorItemTraitStatType.Skill:
                    if (string.Equals(t.StatsTuple.SkillId, "Spellcraft", StringComparison.OrdinalIgnoreCase)) th |= Theme.Caster;
                    break;
                case SotorItemTraitStatType.HealthMax:
                case SotorItemTraitStatType.HealthRegen:
                    th |= Theme.Vitality;
                    break;
                case SotorItemTraitStatType.ShieldHealth:
                    th |= Theme.Ward;
                    break;
                case SotorItemTraitStatType.PartySpeed:
                case SotorItemTraitStatType.MovementSpeed:
                    th |= Theme.Mobility;
                    break;
                case SotorItemTraitStatType.SwingSpeed:
                case SotorItemTraitStatType.Cleave:
                case SotorItemTraitStatType.ShieldDamage:
                case SotorItemTraitStatType.ShieldPenetration:
                    th |= Theme.Melee;
                    break;
                case SotorItemTraitStatType.ArmorPenetration:
                    th |= ranged ? Theme.Ranged : Theme.Melee;
                    break;
                case SotorItemTraitStatType.MissileSpeed:
                case SotorItemTraitStatType.ReloadSpeed:
                case SotorItemTraitStatType.MultiPenetration:
                case SotorItemTraitStatType.ScatterShot:
                    th |= Theme.Ranged;
                    break;
            }
            if (ranged) th |= Theme.Ranged;
            if (kind == SotorItemTraitItemType.Melee) th |= Theme.Melee;

            if (t.ResistanceTuple != null && t.ResistanceTuple.ReductionPercent > 0f) th |= Theme.Ward;

            th |= DamageTheme(t.AdditionalDamageTuple?.DamageType ?? DamageType.Invalid, weapon || ranged || kind == SotorItemTraitItemType.Melee);
            var amp = t.AmplifierTuple?.AmplifiedDamageType ?? DamageType.Invalid;
            if (amp == DamageType.Magical && kind == SotorItemTraitItemType.Armor) th |= Theme.Caster;

            else if (amp == DamageType.Physical && kind == SotorItemTraitItemType.Armor) th |= Theme.Ward;
            else th |= DamageTheme(amp, true);

            string script = t.OnWeaponHitScript?.WeaponScriptName ?? "";
            if (script.Contains("TimeCoolDownReduction")) th |= Theme.Caster;
            if (script.Contains("Undead")) th |= Theme.Holy;
            if (script.Contains("TriggerOnKill") || script.Contains("BloodLeeching") || script.Contains("BloodLetting")) th |= Theme.Undeath;
            if (script.Contains("Revive")) th |= Theme.Vitality;
            if (script.Contains("Defense") || script.Contains("KnockOut")) th |= Theme.Ward;
            if (script.Contains("Headshot") || script.Contains("AmmoRecharge")) th |= Theme.Ranged;
            if (script.Contains("WeaponBuffStack") || script.Contains("BuffStackOnKill") || script.Contains("StealthAttack")
                || script.Contains("BeastSlaying") || script.Contains("BonusDOT")) th |= Theme.Melee;
            if (t.ImbuedStatusEffectId != null && t.ImbuedStatusEffectId.IndexOf("heal", StringComparison.OrdinalIgnoreCase) >= 0)
                th |= Theme.Vitality;

            var fam = FamilyOf(t);
            if (fam == Family.Necromancy || fam == Family.Dark) th |= Theme.Undeath;
            if (fam == Family.Faith) th |= Theme.Holy;
            return th;
        }

        private static Theme DamageTheme(DamageType type, bool offensive)
        {
            switch (type)
            {
                case DamageType.Fire: return Theme.Fire;
                case DamageType.Frost: return Theme.Frost;
                case DamageType.Lightning: return Theme.Lightning;
                case DamageType.Holy: return Theme.Holy;
                case DamageType.Magical: return offensive ? Theme.Arcane : Theme.None;
                case DamageType.Physical: return offensive ? Theme.Melee : Theme.None;
                default: return Theme.None;
            }
        }

        public static int FamilyAffinity(Family a, Family b)
        {
            if (a == Family.Neutral || b == Family.Neutral) return 0;
            if (a == b) return 2;
            Trad ta = TradOf(a), tb = TradOf(b);
            if (ta != Trad.None && tb != Trad.None) return SotorTraditions.Affinity(ta, tb);

            if (IsPseudo(b) && !IsPseudo(a)) return PseudoAffinity(b, a);
            return PseudoAffinity(a, b);
        }

        private static bool IsPseudo(Family f) => f == Family.Faith || f == Family.Runes || f == Family.Wildwood;

        private static int PseudoAffinity(Family pseudo, Family other)
        {
            switch (pseudo)
            {
                case Family.Faith:
                    switch (other)
                    {
                        case Family.Light: return 2;
                        case Family.Life:
                        case Family.Heavens:
                        case Family.Fire: return 1;
                        case Family.Death: return -1;
                        case Family.Necromancy:
                        case Family.Dark: return -2;
                        default: return 0;
                    }
                case Family.Runes:
                    switch (other)
                    {
                        case Family.Metal: return 1;
                        case Family.Faith: return 0;
                        case Family.Necromancy:
                        case Family.Dark: return -2;
                        default: return -1;
                    }
                case Family.Wildwood:
                    switch (other)
                    {
                        case Family.Beasts:
                        case Family.Life:
                        case Family.Heavens:
                        case Family.Light:
                        case Family.High: return 1;
                        case Family.Faith: return 0;
                        case Family.Necromancy:
                        case Family.Dark: return -2;
                        default: return -1;
                    }
                default:
                    return 0;
            }
        }

        private static Trad TradOf(Family f)
        {
            switch (f)
            {
                case Family.Fire: return Trad.Fire;
                case Family.Heavens: return Trad.Heavens;
                case Family.Light: return Trad.Light;
                case Family.Life: return Trad.Life;
                case Family.Beasts: return Trad.Beasts;
                case Family.Metal: return Trad.Metal;
                case Family.Death: return Trad.Death;
                case Family.Necromancy: return Trad.Necromancy;
                case Family.Dark: return Trad.Dark;
                case Family.High: return Trad.High;
                default: return Trad.None;
            }
        }

        public static float PairWeight(SotorItemTrait candidate, SotorItemTrait placed)
        {
            if (candidate == null || placed == null) return 1f;
            if (IsOpposedPair(candidate.ItemTraitStringId, placed.ItemTraitStringId)) return 0f;

            Theme a = ThemesOf(candidate), b = ThemesOf(placed);
            if (Clash(a, b)) return 0f;

            Family fa = FamilyOf(candidate), fb = FamilyOf(placed);
            int ab = FamilyAffinity(fa, fb), ba = FamilyAffinity(fb, fa);
            if (ab <= -2 || ba <= -2) return 0f;
            float family = fa == fb && fa != Family.Neutral ? 4f : FamilyFactor(ab + ba);

            int shared = Count(a & b);
            float theme = shared > 0 ? 1f + 1.25f * shared : (Related(a, b) ? 1f : 0.5f);
            return family * theme;
        }

        private static bool Related(Theme a, Theme b)
        {
            bool Pair(Theme x, Theme y) => ((a & x) != 0 && (b & y) != 0) || ((a & y) != 0 && (b & x) != 0);
            return Pair(Theme.Caster, Theme.Arcane) || Pair(Theme.Ward, Theme.Vitality);
        }

        private static float FamilyFactor(int sum)
        {
            if (sum <= -3) return 0.15f;
            switch (sum)
            {
                case -2: return 0.3f;
                case -1: return 0.5f;
                case 0: return 1f;
                case 1: return 1.4f;
                case 2: return 2f;
                case 3: return 2.6f;
                default: return 3f;
            }
        }

        private static bool Clash(Theme a, Theme b)
        {
            bool Has(Theme x, Theme f) => (x & f) != 0;
            if (Has(a, Theme.Fire) && Has(b, Theme.Frost) || Has(a, Theme.Frost) && Has(b, Theme.Fire)) return true;
            if (Has(a, Theme.Holy) && Has(b, Theme.Undeath) || Has(a, Theme.Undeath) && Has(b, Theme.Holy)) return true;
            return false;
        }

        private static bool IsOpposedPair(string x, string y)
        {
            foreach (var pair in Opposed)
            {
                if ((pair[0] == x && pair[1] == y) || (pair[0] == y && pair[1] == x)) return true;
            }
            return false;
        }

        private static int Count(Theme t)
        {
            int n = 0;
            for (int v = (int)t; v != 0; v &= v - 1) n++;
            return n;
        }

        private static float AnchorWeight(SotorItemTrait t, ItemObject item, Family anchorFamily)
        {
            float w = 1f;
            if (anchorFamily != Family.Neutral)
            {
                Family f = FamilyOf(t);
                if (f == anchorFamily) w *= 5f;
                else if (FamilyAffinity(anchorFamily, f) <= -2 || FamilyAffinity(f, anchorFamily) <= -2) w *= 0.05f;
            }
            if (item == null) return w;
            Theme th = ThemesOf(t);
            bool Has(Theme f) => (th & f) != 0;
            if (item.HasArmorComponent)
            {
                if (Has(Theme.Caster)) w *= anchorFamily != Family.Neutral ? 2.5f : 1.6f;
                if (Has(Theme.Ward)) w *= 1.4f;
                if (Has(Theme.Vitality)) w *= 1.3f;
            }
            else if (item.WeaponComponent?.PrimaryWeapon != null)
            {
                var wpn = item.WeaponComponent.PrimaryWeapon;
                if (wpn.IsRangedWeapon || wpn.IsAmmo)
                {
                    if (Has(Theme.Ranged)) w *= 1.8f;
                }
                else if (wpn.IsShield)
                {
                    if (Has(Theme.Ward)) w *= 1.6f;
                }
                else
                {
                    if (Has(Theme.Melee)) w *= 1.6f;
                    if (Has(Theme.Fire) || Has(Theme.Frost) || Has(Theme.Lightning) || Has(Theme.Arcane)) w *= 1.3f;
                    if (Has(Theme.Holy) || Has(Theme.Undeath)) w *= 1.2f;
                }
            }
            return w;
        }

        public static Family FamilyOfLore(string loreId)
        {
            switch (loreId ?? "")
            {
                case SotorLores.LoreOfFire: return Family.Fire;
                case SotorLores.LoreOfHeavens: return Family.Heavens;
                case SotorLores.LoreOfLight: return Family.Light;
                case SotorLores.LoreOfLife: return Family.Life;
                case SotorLores.LoreOfBeasts: return Family.Beasts;
                case SotorLores.LoreOfMetal: return Family.Metal;
                case SotorLores.LoreOfDeath: return Family.Death;
                case SotorLores.LoreOfNecromancy: return Family.Necromancy;
                case SotorLores.DarkMagic: return Family.Dark;
                case SotorLores.HighMagic: return Family.High;
                default: return Family.Neutral;
            }
        }

        public static List<string> PickSet(IList<SotorItemTrait> fitting, int count, Func<int, float> roll,
            ItemObject item = null, string anchorLore = null)
        {
            var picked = new List<SotorItemTrait>();
            var result = new List<string>();
            if (fitting == null || count <= 0 || roll == null) return result;
            Family anchor = FamilyOfLore(anchorLore);

            var pool = new List<SotorItemTrait>();
            foreach (var t in fitting)
            {
                if (t != null && !pool.Exists(p => p.ItemTraitStringId == t.ItemTraitStringId)) pool.Add(t);
            }
            pool.Sort((x, y) => string.CompareOrdinal(x.ItemTraitStringId, y.ItemTraitStringId));

            var weights = new float[pool.Count];
            for (int k = 0; k < count && pool.Count > 0; k++)
            {
                float total = 0f;
                for (int i = 0; i < pool.Count; i++)
                {
                    float w;
                    if (picked.Count == 0)
                    {
                        w = AnchorWeight(pool[i], item, anchor);
                    }
                    else
                    {
                        w = 1f;
                        foreach (var p in picked)
                        {
                            w *= PairWeight(pool[i], p);
                            if (w <= 0f) break;
                        }
                    }
                    weights[i] = w;
                    total += w;
                }
                if (total <= 0f) break;
                float r = roll(k) * total;
                int chosen = pool.Count - 1;
                for (int i = 0; i < pool.Count; i++)
                {
                    r -= weights[i];
                    if (r < 0f)
                    {
                        chosen = i;
                        break;
                    }
                }
                if (weights[chosen] <= 0f) break;
                picked.Add(pool[chosen]);
                result.Add(pool[chosen].ItemTraitStringId);
                pool.RemoveAt(chosen);
                weights = new float[pool.Count];
            }
            return result;
        }

        public static string Describe(SotorItemTrait t) => t == null ? "?" : $"{FamilyOf(t)}[{ThemesOf(t)}]";
    }
}
