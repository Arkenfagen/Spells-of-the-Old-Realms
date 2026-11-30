using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorSpectralDead
    {
        public const float PhysicalResist = 0.75f;
        public const float HolyWeakness = 0.5f;
        public const float FrostShare = 0.95f;
        public const float FrostAmp = 0.45f;

        private static readonly HashSet<string> Ghosts = new HashSet<string>
        {
            "sotor_spirit_host", "sotor_cairn_wraith", "sotor_crypt_wraith", "sotor_hex_wraith", "sotor_hell_wraith",
        };

        public const string SpiritHostId = "sotor_spirit_host";
        public const string WightKingId = "sotor_wight_king";

        public static bool IsSpectral(BasicCharacterObject character) => character != null && Ghosts.Contains(character.StringId);

        public static bool IsRiteUnit(BasicCharacterObject character)
            => character != null && (Ghosts.Contains(character.StringId) || character.StringId == WightKingId);

        public const string WightKingReplacementId = "sotor_grave_champion";

        public static void RetireWightKings()
        {
            try
            {
                var objects = TaleWorlds.ObjectSystem.MBObjectManager.Instance;
                var from = objects?.GetObject<TaleWorlds.CampaignSystem.CharacterObject>(WightKingId);
                var to = objects?.GetObject<TaleWorlds.CampaignSystem.CharacterObject>(WightKingReplacementId);
                if (from == null || to == null) return;
                int n = 0;
                foreach (var party in TaleWorlds.CampaignSystem.Party.MobileParty.All)
                {
                    if (party == null) continue;
                    n += Swap(party.MemberRoster, from, to);
                    n += Swap(party.PrisonRoster, from, to);
                }
                foreach (var settlement in TaleWorlds.CampaignSystem.Settlements.Settlement.All)
                {
                    var p = settlement?.Party;
                    if (p == null) continue;
                    n += Swap(p.MemberRoster, from, to);
                    n += Swap(p.PrisonRoster, from, to);
                }
                if (n > 0) SotorLog.Info($"Wight Kings retired: {n} became Undead Captains.");
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"Wight Kings retired: the swap failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static int Swap(TaleWorlds.CampaignSystem.Roster.TroopRoster roster, TaleWorlds.CampaignSystem.CharacterObject from,
            TaleWorlds.CampaignSystem.CharacterObject to)
        {
            if (roster == null) return 0;
            int i = roster.FindIndexOfTroop(from);
            if (i < 0) return 0;
            int number = roster.GetElementNumber(i), wounded = roster.GetElementWoundedNumber(i);
            if (number <= 0) return 0;
            roster.AddToCounts(from, -number, false, -wounded);
            roster.AddToCounts(to, number, false, wounded);
            return number;
        }

        public static bool IsSpectral(Agent agent) => agent != null && IsSpectral(agent.Character);

        public const float ArenaPhysicalResist = 0.5f;

        private const string ArenaScene = "sotor_gravemoot_arena";

        public static float PhysicalResistNow
        {
            get
            {
                try
                {
                    return Mission.Current?.Scene?.GetName() == ArenaScene ? ArenaPhysicalResist : PhysicalResist;
                }
                catch
                {
                    return PhysicalResist;
                }
            }
        }

        public static void AddInnateResist(Agent victim, float[] resistByType)
        {
            if (!IsSpectral(victim) || resistByType == null) return;
            resistByType[(int)DamageType.Physical] += PhysicalResistNow;
            resistByType[(int)DamageType.Holy] -= HolyWeakness;
        }

        public static void AddInnateAttack(Agent attacker, float[] ampByType)
        {
            if (!IsSpectral(attacker) || ampByType == null) return;
            ampByType[(int)DamageType.Frost] += FrostAmp;
        }

        public static float FrostShareFor(Agent attacker) => IsSpectral(attacker) ? FrostShare : 0f;

        public static float SpellFactor(Agent victim, DamageType type)
        {
            if (!IsSpectral(victim)) return 1f;
            if (type == DamageType.Physical) return 1f - PhysicalResistNow;
            if (type == DamageType.Holy) return 1f + HolyWeakness;
            return 1f;
        }
    }

    public class SotorSpiritHostGlideMissionLogic : MissionLogic
    {
        public const string ActionSetId = "as_sotor_spirit_host_warrior";
        private static bool _reported;

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            try
            {
                if (agent == null || !agent.IsHuman || agent.Character?.StringId != SotorSpectralDead.SpiritHostId) return;
                MBActionSet set = MBActionSet.GetActionSet(ActionSetId);
                if (!set.IsValid)
                {
                    if (!_reported) SotorLog.Warn($"Spirit Host: action set {ActionSetId} is missing; it walks.");
                    _reported = true;
                    return;
                }
                AnimationSystemData data = agent.Monster.FillAnimationSystemData(set, agent.Character.GetStepSize(), false);
                agent.SetActionSet(ref data);
                if (!_reported) SotorLog.Info($"Spirit Host: glides ({ActionSetId}).");
                _reported = true;
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"Spirit Host: glide failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
