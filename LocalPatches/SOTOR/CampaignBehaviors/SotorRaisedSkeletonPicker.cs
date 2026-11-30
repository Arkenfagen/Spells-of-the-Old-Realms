using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorRaisedSkeletonPicker
    {
        public enum Role { Sword, Polearm, Archer, Cavalry, HorseArcher }

        public const string BaseSkeletonId = "sotor_skeleton";

        private static readonly string[] SwordLine =
        {
            "sotor_skeleton", "sotor_skeleton_swordsman", "sotor_skeleton_warrior", "sotor_crypt_warrior",
            "sotor_grave_guard_warrior", "sotor_grave_guard_warrior", "sotor_grave_guard_seneschal",
        };
        private static readonly string[] PolearmLine =
        {
            "sotor_skeleton", "sotor_skeleton_spearman", "sotor_skeleton_guard", "sotor_crypt_guard",
            "sotor_grave_guard_spearman", "sotor_grave_guard_spearman", "sotor_grave_guardian",
        };
        private static readonly string[] ArcherLine =
        {
            "sotor_skeleton_archer", "sotor_skeleton_archer", "sotor_skeleton_archer", "sotor_crypt_archer",
            "sotor_grave_guard_archer", "sotor_grave_guard_archer", "sotor_grave_marksman",
        };
        private static readonly string[] KnightLine =
        {
            null, null, null, null, "sotor_black_knight", "sotor_black_knight", "sotor_hell_knight",
        };
        private static readonly string[] HorseArcherLine =
        {
            null, null, null, null, "sotor_skeleton_horse_archer", "sotor_skeleton_horse_archer", "sotor_grave_horse_archer",
        };

        public static int ClampTier(int tier)
        {
            if (tier <= 0) return 0;
            if (tier >= 6) return 6;
            return tier == 5 ? 4 : tier;
        }

        public static Role RoleOf(CharacterObject troop)
        {
            if (troop == null) return Role.Sword;
            switch (troop.DefaultFormationClass)
            {
                case FormationClass.HorseArcher:
                    return Role.HorseArcher;
                case FormationClass.Cavalry:
                case FormationClass.LightCavalry:
                case FormationClass.HeavyCavalry:
                    return Role.Cavalry;
                case FormationClass.Ranged:
                case FormationClass.Skirmisher:
                    return Role.Archer;
            }

            bool shield = false, polearm = false;
            Equipment kit = null;
            try { kit = troop.FirstBattleEquipment; } catch { }
            if (kit != null)
            {
                if (kit[EquipmentIndex.Horse].Item != null) return Role.Cavalry;
                for (var i = EquipmentIndex.Weapon0; i <= EquipmentIndex.Weapon3; i++)
                {
                    var item = kit[i].Item;
                    if (item == null) continue;
                    if (item.ItemType == ItemObject.ItemTypeEnum.Shield) shield = true;
                    else if (item.ItemType == ItemObject.ItemTypeEnum.Polearm) polearm = true;
                }
            }
            return shield && !polearm ? Role.Sword : Role.Polearm;
        }

        public static string SkeletonIdFor(CharacterObject dead)
        {
            if (dead == null) return BaseSkeletonId;
            int t = ClampTier(dead.Tier);
            switch (RoleOf(dead))
            {
                case Role.HorseArcher: return HorseArcherLine[t] ?? ArcherLine[t];
                case Role.Cavalry: return KnightLine[t] ?? PolearmLine[t];
                case Role.Archer: return ArcherLine[t];
                case Role.Sword: return SwordLine[t];
                default: return PolearmLine[t];
            }
        }

        public static CharacterObject SkeletonFor(CharacterObject dead) => SkeletonFor(dead, 0);

        public static CharacterObject SkeletonFor(CharacterObject dead, int weakLift)
        {
            int t = dead == null ? 0 : ClampTier(dead.Tier);
            if (weakLift > 0 && t <= 1) t = ClampTier(t + weakLift);
            var role = dead == null ? Role.Sword : RoleOf(dead);
            string[] own;
            switch (role)
            {
                case Role.HorseArcher: own = HorseArcherLine; break;
                case Role.Cavalry: own = KnightLine; break;
                case Role.Archer: own = ArcherLine; break;
                case Role.Sword: own = SwordLine; break;
                default: own = PolearmLine; break;
            }

            var order = role == Role.HorseArcher
                ? new[] { own, ArcherLine, PolearmLine, SwordLine }
                : new[] { own, PolearmLine, SwordLine, ArcherLine };
            foreach (var line in order)
            {
                for (int tier = t; tier >= 0; tier--)
                {
                    var troop = Resolve(line[tier]);
                    if (troop != null) return troop;
                }
            }
            return Resolve(BaseSkeletonId);
        }

        private static CharacterObject Resolve(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return MBObjectManager.Instance?.GetObject<CharacterObject>(id);
        }

        public static List<CharacterObject> DeadFromRoster(MapEvent mapEvent)
        {
            var dead = new List<CharacterObject>();
            if (mapEvent == null || mapEvent.DefeatedSide == BattleSideEnum.None) return dead;
            foreach (var party in mapEvent.PartiesOnSide(mapEvent.DefeatedSide))
            {
                foreach (var troop in party.Troops)
                {
                    if (troop.IsKilled && troop.Troop != null && !troop.Troop.IsHero) dead.Add(troop.Troop);
                }
            }
            return dead;
        }

        public static List<CharacterObject> DeadFromTally(MapEvent mapEvent)
        {
            var dead = new List<CharacterObject>();
            if (mapEvent == null || mapEvent.DefeatedSide == BattleSideEnum.None) return dead;
            foreach (var party in mapEvent.PartiesOnSide(mapEvent.DefeatedSide))
            {
                var tally = party.DiedInBattle;
                if (tally == null) continue;
                foreach (var e in tally.GetTroopRoster())
                {
                    if (e.Character == null || e.Character.IsHero) continue;
                    for (int i = 0; i < e.Number; i++) dead.Add(e.Character);
                }
            }
            return dead;
        }

        public static Dictionary<CharacterObject, int> Pick(List<CharacterObject> dead, int count) => Pick(dead, count, 0);

        public static Dictionary<CharacterObject, int> Pick(List<CharacterObject> dead, int count, int weakLift)
        {
            var result = new Dictionary<CharacterObject, int>();
            if (count <= 0) return result;
            var pool = dead ?? new List<CharacterObject>();
            int n = pool.Count;
            for (int k = 0; k < count; k++)
            {
                CharacterObject corpse = null;
                if (k < n)
                {
                    int j = k + MBRandom.RandomInt(n - k);
                    var tmp = pool[k]; pool[k] = pool[j]; pool[j] = tmp;
                    corpse = pool[k];
                }
                var troop = SkeletonFor(corpse, weakLift);
                if (troop == null) continue;
                result.TryGetValue(troop, out int had);
                result[troop] = had + 1;
            }
            return result;
        }

        public static string Describe(Dictionary<CharacterObject, int> picks)
        {
            if (picks == null || picks.Count == 0) return "none";
            return string.Join(", ", picks.OrderByDescending(kv => kv.Value)
                                          .Select(kv => $"{kv.Value}x {kv.Key.StringId} (T{kv.Key.Tier})"));
        }
    }
}
