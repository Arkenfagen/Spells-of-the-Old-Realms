using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorWitchHunters
    {
        public const string InquisitorId = "sotor_wh_inquisitor", HalderId = "sotor_wh_halder";

        private static readonly Dictionary<string, int> RankById = new Dictionary<string, int>
        {
            { "sotor_wh_retinue", 1 }, { "sotor_wh_zealot", 1 },
            { "sotor_wh_retinue_hunter", 2 }, { "sotor_wh_templar", 2 },
            { "sotor_wh_retinue_headhunter", 3 }, { "sotor_wh_warrior_priest", 3 },
            { InquisitorId, 3 }, { HalderId, 3 },
        };

        private static readonly float[] MagicResistByRank = { 0f, 0.15f, 0.20f, 0.35f };
        private static readonly float[] HolyAmpByRank = { 0f, 0.35f, 0.50f, 0.70f };
        public const float HolyShare = 0.5f;

        public static int Rank(BasicCharacterObject character) =>
            character?.StringId != null && RankById.TryGetValue(character.StringId, out int r) ? r : 0;

        public static int Rank(Agent agent) => agent == null ? 0 : Rank(agent.Character);

        public static float MagicResist(BasicCharacterObject character) => MagicResistByRank[Rank(character)];
        public static float HolyAmp(BasicCharacterObject character) => HolyAmpByRank[Rank(character)];

        public const string FlagellantId = "sotor_wh_flagellant", ProphetId = "sotor_wh_prophet";
        public const float FlagellantPhysicalResist = 0.25f, FlagellantHolyShare = 0.25f;

        private static float FlagellantHolyAmp(BasicCharacterObject c) =>
            c?.StringId == FlagellantId ? 0.10f : c?.StringId == ProphetId ? 0.25f : 0f;

        public static bool IsFlagellant(BasicCharacterObject c) => c?.StringId == FlagellantId || c?.StringId == ProphetId;

        public static bool IsUnbreakable(BasicCharacterObject c) => IsFlagellant(c) || c?.StringId == HalderId;

        public static void AddInnateResist(Agent victim, float[] resistByType)
        {
            if (resistByType == null) return;
            if (IsFlagellant(victim?.Character)) resistByType[(int)DamageType.Physical] += FlagellantPhysicalResist;
            int rank = Rank(victim);
            if (rank == 0) return;
            resistByType[(int)DamageType.Magical] += MagicResistByRank[rank];
        }

        public static void AddInnateAttack(Agent attacker, float[] ampByType)
        {
            if (ampByType == null) return;
            if (IsFlagellant(attacker?.Character)) ampByType[(int)DamageType.Holy] += FlagellantHolyAmp(attacker.Character);
            int rank = Rank(attacker);
            if (rank == 0) return;
            ampByType[(int)DamageType.Holy] += HolyAmpByRank[rank];
        }

        public static float HolyShareFor(Agent attacker) =>
            Rank(attacker) > 0 ? HolyShare : IsFlagellant(attacker?.Character) ? FlagellantHolyShare : 0f;

        public static float SpellFactor(Agent victim, DamageType type)
        {
            if (type == DamageType.Physical && IsFlagellant(victim?.Character)) return 1f - FlagellantPhysicalResist;
            int rank = Rank(victim);
            if (rank == 0 || type != DamageType.Magical) return 1f;
            return 1f - MagicResistByRank[rank];
        }
    }
}
