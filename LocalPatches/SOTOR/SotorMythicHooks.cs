using System;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("SOTOR_Mythic")]

namespace SOTOR
{

    public static class SotorMythicHooks
    {

        public static bool Loaded;

        public static Func<Hero, bool> IsLich = _ => false;
        public static Func<Hero, bool> IsVampire = _ => false;
        public static Func<Hero, bool> OnLichPath = _ => false;
        public static Func<Hero, bool> WalksAscension = _ => false;
        public static Func<Hero, bool> HasBlastOfAgony = _ => false;

        public static Func<bool> HasSanctum = () => false;

        public static Func<string, bool> BloodFlag = _ => false;
        public static Action<string> SetBloodFlag = _ => { };

        public static Func<Hero, string, bool> VampireUpgradeOpen = (hero, which) => false;

        public static Action<Hero> OnStudied = _ => { };

        public static Func<bool> RitesCheaper = () => false;
        public static Func<Hero, bool> CanFeed = _ => false;
        public static Func<Hero, bool> CanHoldRites = _ => false;
        public static Func<int> AscensionBatchesPerHour = () => 1;
        public static Action<int> OnFed = _ => { };
        public static Action<int> OnPrisonersSacrificed = _ => { };

        public static Func<Hero, int> LordAltarState = _ => 0;
        public static Func<Hero, TextObject> FirstLordBlock = _ => null;
        public static Func<Hero, bool> CanRaiseLords = _ => false;
        public static Func<Hero, string, bool> RaiseLordHidden = (lord, where) => false;
        public static Func<Hero, string, bool> RaiseLord = (lord, where) => false;
        public static Action<Hero> NoteFirstLord = _ => { };
        public static Action<Hero, bool> OnLordSacrificed = (lord, risen) => { };

        public static Func<Settlement, bool> IsSanctum = _ => false;
        public static Func<Settlement, bool> IsLair = _ => false;
        public static Func<Settlement, bool> WantsGraveyard = _ => false;

        public static Func<MapEvent, bool> IsSanctumClaimFight = _ => false;
        public static float SanctumClaimLootShare = 1f, SanctumClaimHoardShare = 1f;

        public static Func<bool> SanctumDeadOpen = () => false;
        public static Action OpenSanctumDead = () => { };

        public static Func<Hero, bool> NoArmourPenalty = _ => false;
        public static Func<Hero, float> RegenFactor = _ => 1f;
        public static Func<Hero, float> MaxWindsFactor = _ => 1f;
        public static Func<Hero, float> RaiseChanceBonus = _ => 0f;

        public const float LichSkeletonAddBack = 0.75f;

        public static Func<Hero, bool> HasLichGifts = h => IsLich(h);
        public static Func<BasicCharacterObject, bool> IsVampireTroop = _ => false;

        public static Func<BasicCharacterObject, bool> IsUnbreakableHero = _ => false;

        public static Func<BasicCharacterObject, bool> AlwaysKnockedOut = _ => false;
        public static Func<BasicCharacterObject, float> TroopPhysicalDamage = _ => 0f;
        public static Func<BasicCharacterObject, float> TroopPhysicalResist = _ => 0f;
        public const float TroopHolyWeakness = 0.5f;

        public static Func<BasicCharacterObject, float> TroopKillHeal = _ => 0f;
        public static Func<Hero, int> FuryKillHeal = _ => 0;

        public static Func<BasicCharacterObject, bool> IsUndeadCreature = _ => false;

        public static Func<Hero, bool> IsMythicHero = _ => false;

        public static Func<BasicCharacterObject, bool> CastsAsLich = _ => false;
        public static Func<BasicCharacterObject, System.Collections.Generic.List<string>> LichLikeAbilities = _ => null;

        public static Func<Hero, string[][]> PathSpellbookRows = _ => null;
        public static Action<Agent, float[]> AddInnateAttack = (agent, amps) => { };
        public static Action<Agent, float[]> AddInnateResist = (agent, resists) => { };
        public static Func<Agent, DamageType, float> SpellFactor = (agent, type) => 1f;
        public static Func<Agent, float> MoveBonus = _ => 0f;
        public static Func<Agent, float> AttackBonus = _ => 0f;

        public static Func<Agent, bool> CastingHeld = _ => false;

        public static Func<CharacterObject, bool> UpgradeLocked = _ => false;
        public static Func<CharacterObject, bool> UpgradeNeedsKnighthood = _ => false;

        public static Func<Hero, bool> IsUndeadLord = _ => false;
        public static Func<Agent, bool> IsUndeadLordAgent = _ => false;
        public static Func<Agent, bool> HasSkeletonRace = _ => false;

        public static Func<string, bool> IsRegalia = _ => false;

        public static Func<Mission, bool> SpellsOn = _ => false;

        public static Func<Mission, bool> BansMagic = _ => false;

        public static Func<Mission, bool> IsMythicMission = _ => false;

        public static Func<Agent, float> AgentSize = _ => 0f;

        public static Func<Agent, bool> IsTroll = _ => false;
        public static float TrollAttackSpeed = 1f;

        public static Func<float> SneakBossCap = () => 0f;

        public static Func<Settlement, CharacterObject> BarrowBossOverride = _ => null;

        public static Func<Agent, bool> IsBarrowBoss = _ => false;

        public static T Ask<T>(Func<T> question, T fallback)
        {
            try
            {
                return question();
            }
            catch
            {
                return fallback;
            }
        }
    }
}
