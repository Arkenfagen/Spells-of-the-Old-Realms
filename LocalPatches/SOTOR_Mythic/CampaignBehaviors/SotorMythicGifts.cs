using System;
using System.Collections.Generic;
using HarmonyLib;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMythicGifts
    {

        private static int _vampireRace = -2;

        private static Hero HeroOf(Agent agent) => (agent?.Character as CharacterObject)?.HeroObject;

        public static bool IsVampireRace(Agent agent)
        {
            if (agent?.Character == null) return false;
            if (_vampireRace == -2) _vampireRace = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
            return _vampireRace > 0 && agent.Character.Race == _vampireRace;
        }

        public static bool IsElder(Agent agent) => agent?.Character?.StringId == SotorMentorDialogs.VampireId;

        public enum UndeadKind { None, PlayerVampire, PlayerLich, AncientVampire, Vampire, Lich, Skeleton, Spirit, LesserLich }

        public static UndeadKind KindOf(Hero hero)
        {
            if (hero == null || !CampaignOn) return UndeadKind.None;
            if (hero == Hero.MainHero)
            {
                if (SotorMythicPathBehavior.IsLich(hero)) return UndeadKind.PlayerLich;
                return SotorMythicPathBehavior.IsVampire(hero) && SotorMythicPathBehavior.BloodTier(hero) > 0 ? UndeadKind.PlayerVampire : UndeadKind.None;
            }
            string id = hero.StringId;
            if (IsAncientVampireId(id)) return UndeadKind.AncientVampire;
            if (IsLichId(id)) return UndeadKind.Lich;
            if (id == SotorMentorHeroes.WraithId) return UndeadKind.Spirit;
            if (id == SotorMentorHeroes.ServantId && SotorServantInterlude.Ending == SotorServantInterlude.EndRisen && hero.IsAlive) return UndeadKind.LesserLich;
            if (SotorMythicPathBehavior.IsThrall(hero) || IsVampireRaceHero(hero)) return UndeadKind.Vampire;
            if (SotorUndeadLordsBehavior.IsUndead(hero)) return UndeadKind.Skeleton;
            return UndeadKind.None;
        }

        public static UndeadKind KindOf(Agent agent)
        {
            string id = agent?.Character?.StringId;
            if (id == null) return UndeadKind.None;
            if (IsAncientVampireId(id)) return UndeadKind.AncientVampire;
            return KindOf(HeroOf(agent));
        }

        public static bool IsAncientVampireId(string id) => id == SotorMentorDialogs.VampireId || id == SotorMentorHeroes.CountessId
                                                            || id == SotorMentorHeroes.CalibanId;

        public static bool IsUndeadHero(Hero hero) => KindOf(hero) != UndeadKind.None;

        private static int _undeadRace = -2;

        public static bool IsUndeadCreature(BasicCharacterObject character)
        {
            if (character == null) return false;
            try
            {
                if (_vampireRace == -2) _vampireRace = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (_undeadRace == -2) _undeadRace = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.RaceId);
                int race = character.Race;
                if ((_vampireRace > 0 && race == _vampireRace) || (_undeadRace > 0 && race == _undeadRace)) return true;
                return IsVampireTroop(character) || IsUndeadHero((character as CharacterObject)?.HeroObject);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsVampireRaceHero(Hero hero)
        {
            if (hero?.CharacterObject == null) return false;
            if (_vampireRace == -2) _vampireRace = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
            return _vampireRace > 0 && hero.CharacterObject.Race == _vampireRace;
        }

        public static bool IsLichId(string id) => id == SotorMentorDialogs.LichId || id == SotorMentorDialogs.VisitingLichId
                                                  || id == SotorMentorHeroes.VeiledLichId;

        public const float RaisedPhysicalResist = 0.10f, RaisedHealth = 0.10f;

        private struct VampireGift
        {
            public float Run, Swing, Damage, Ward, KillHeal;
        }

        private const float VampireShare = 0.5f;

        public const int RowanGapUntrained = 2, RowanGapTrained = 1, RowanTrainedSpars = 5;

        public static bool IsRowan(Hero hero)
            => hero != null && hero.CharacterObject?.OriginalCharacter?.StringId == AbilitySystem.Missions.SotorVampireHouse.RowanId;

        public static int RowanTier()
        {
            int yours = Hero.MainHero != null && CampaignOn ? SotorMythicPathBehavior.BloodTier(Hero.MainHero) : 0;
            int gap = SotorBloodPath.Get(SotorBloodPath.KSparred) >= RowanTrainedSpars ? RowanGapTrained : RowanGapUntrained;
            return Math.Max(1, Math.Min(yours, TopTier) - gap);
        }

        private static bool GiftTier(Hero hero, UndeadKind kind, out int tier, out bool halved)
        {
            tier = 0;
            halved = false;
            switch (kind)
            {
                case UndeadKind.PlayerVampire: tier = hero != null ? SotorMythicPathBehavior.BloodTier(hero) : 0; return tier > 0;
                case UndeadKind.AncientVampire: tier = TopTier; return true;
                case UndeadKind.Vampire:
                    if (IsRowan(hero)) { tier = RowanTier(); return true; }
                    tier = TopTier;
                    halved = true;
                    return true;
                default: return false;
            }
        }

        private static bool VampireGifts(Agent agent, out VampireGift gift)
        {
            UndeadKind kind = KindOf(agent);
            if (kind == UndeadKind.PlayerVampire) return VampireGifts(kind, PlayerBloodTier(agent), false, out gift);
            Hero hero = HeroOf(agent);
            if (!GiftTier(hero, kind, out int tier, out bool halved)) { gift = default(VampireGift); return false; }
            return VampireGifts(kind, tier, halved, out gift);
        }

        private static bool VampireGifts(UndeadKind kind, int tier, bool halved, out VampireGift gift)
        {
            gift = default(VampireGift);
            if (kind != UndeadKind.PlayerVampire && kind != UndeadKind.AncientVampire && kind != UndeadKind.Vampire) return false;
            gift.Run = NightRun(tier);
            gift.Swing = NightSwing(tier);
            gift.Damage = NightDamage(tier);
            gift.Ward = NightWard(tier);
            gift.KillHeal = 1f + Math.Min(tier, TopTier);
            if (halved)
            {
                gift.Run *= VampireShare;
                gift.Swing *= VampireShare;
                gift.Damage *= VampireShare;
                gift.Ward *= VampireShare;
                gift.KillHeal = 4f;
            }
            return true;
        }

        private static readonly Dictionary<string, int> VampireTroopRanks = new Dictionary<string, int>
        {
            { "sotor_vampire_spawn", 1 }, { "sotor_vampire_bloodsworn", 2 }, { "sotor_blood_knight", 2 },
            { "sotor_blood_dragon", 3 }, { "sotor_blood_dragon_knight", 3 },

            { "sotor_blood_exemplar", 4 }, { "sotor_blood_dragon_elite", 4 },

            { "sotor_gravemoot_guard", 2 },
        };
        private static readonly float[] TroopPhysicalResistByRank = { 0f, 0.10f, 0.20f, 0.30f, 0.30f };
        private static readonly float[] TroopPhysicalDamageByRank = { 0f, 0.10f, 0.10f, 0.20f, 0.35f };
        public const float TroopHolyWeakness = 0.5f;

        public static int VampireTroopRank(BasicCharacterObject character)
            => character != null && VampireTroopRanks.TryGetValue(character.StringId, out int rank) ? rank : 0;

        public static bool IsVampireTroop(BasicCharacterObject character) => VampireTroopRank(character) > 0;

        public static bool IsVampireTroop(Agent agent) => IsVampireTroop(agent?.Character);

        public static float TroopPhysicalResist(BasicCharacterObject character) => TroopPhysicalResistByRank[VampireTroopRank(character)];

        public static float TroopPhysicalDamage(BasicCharacterObject character) => TroopPhysicalDamageByRank[VampireTroopRank(character)];

        public const float NightHealFactor = 1.5f, StealthHealFactor = 3f;

        private static bool CampaignOn => Campaign.Current != null;

        public static int PlayerBloodTier(Agent agent)
        {
            if (!CampaignOn) return 0;
            Hero h = HeroOf(agent);
            return h != null && h == Hero.MainHero ? SotorMythicPathBehavior.BloodTier(h) : 0;
        }

        public static bool IsThrallAgent(Agent agent)
        {
            if (!CampaignOn) return false;
            Hero h = HeroOf(agent);
            return h != null && SotorMythicPathBehavior.IsThrall(h);
        }

        public static bool IsLichAgent(Agent agent)
        {
            if (!CampaignOn) return false;
            Hero h = HeroOf(agent);
            return h != null && SotorMythicPathBehavior.IsLich(h);
        }

        public const int NightFrom = 20, NightUntil = 6;

        public static bool IsVampireNight
        {
            get
            {
                if (!CampaignOn) return false;
                int hour = (int)Math.Floor(CampaignTime.Now.CurrentHourInDay);
                return hour >= NightFrom || hour < NightUntil;
            }
        }

        private static bool IsNight => IsVampireNight;

        private static bool InStealth => Mission.Current != null && Mission.Current.Mode == MissionMode.Stealth;

        public const float RunPerTier = 0.025f, RunNight = 0.05f, RunSneaking = 0.10f;
        public const float SwingPerTier = 0.02f, SwingNight = 0.04f;
        public const float DamagePerTier = 0.025f, DamageNight = 0.05f;
        public const float DayShare = 0.5f;
        private const int TopTier = 8;

        private static float TimeShare => IsNight ? 1f : DayShare;

        public static float NightRun(int tier) => RunPerTier * Math.Min(tier, TopTier) + RunNight;
        public static float NightSwing(int tier) => SwingPerTier * Math.Min(tier, TopTier) + SwingNight;
        public static float NightDamage(int tier) => DamagePerTier * Math.Min(tier, TopTier) + DamageNight;
        public static float NightWard(int tier) => Math.Min(0.24f, 0.03f * tier);

        public static float MoveBonus(Agent agent)
        {
            if (!VampireGifts(agent, out VampireGift gift)) return 0f;

            bool sneaking = PlayerBloodTier(agent) > 0 && InStealth;
            return gift.Run * TimeShare + (sneaking ? RunSneaking : 0f);
        }

        public static float AttackBonus(Agent agent) => VampireGifts(agent, out VampireGift gift) ? gift.Swing * TimeShare : 0f;

        public static float DamageBonus(Agent agent) => VampireGifts(agent, out VampireGift gift) ? gift.Damage * TimeShare : 0f;

        public static void AddInnateAttack(Agent attacker, float[] ampByType)
        {
            if (attacker == null || ampByType == null || !attacker.IsHuman) return;
            try
            {
                float bonus = DamageBonus(attacker) + TroopPhysicalDamage(attacker.Character);
                if (bonus > 0f) ampByType[(int)DamageType.Physical] += bonus;
            }
            catch
            {

            }
        }

        public static float Ward(Agent agent) => VampireGifts(agent, out VampireGift gift) ? gift.Ward * TimeShare : 0f;

        private static readonly float[] TroopKillHealByRank = { 0f, 2f, 3f, 4f, 5f };

        public static float TroopKillHeal(BasicCharacterObject character) => TroopKillHealByRank[VampireTroopRank(character)];

        public static int FuryKillHeal(Hero hero)
        {
            int tier = hero != null && hero == Hero.MainHero && CampaignOn ? SotorMythicPathBehavior.BloodTier(hero) : 0;
            return tier > 0 ? 1 + tier : 0;
        }

        public static float KillHeal(Agent killer, bool stealth)
        {
            float heal;
            if (PlayerBloodTier(killer) > 0) heal = SotorRedFury.IsActive(killer) && VampireGifts(killer, out VampireGift mine) ? mine.KillHeal : 0f;

            else if (VampireGifts(killer, out VampireGift gift))
                heal = !IsRowan(HeroOf(killer)) || AbilitySystem.Missions.SotorSparFury.IsBurning(killer) ? gift.KillHeal : 0f;
            else heal = TroopKillHeal(killer?.Character);
            if (heal > 0f && IsNight) heal *= NightHealFactor;
            return stealth ? heal * StealthHealFactor : heal;
        }

        public static string[][] SpellbookRows(Hero hero)
        {
            if (hero == null || !CampaignOn) return null;
            try
            {
                UndeadKind kind = KindOf(hero);
                if (kind == UndeadKind.None) return null;
                string label, value;
                switch (kind)
                {
                    case UndeadKind.PlayerLich:
                    {
                        var lich = SotorText.GetObject("sotor_myth_sb_val_lich");
                        lich.SetTextVariable("WINDS", Pct(LichWindsFactor - 1f));
                        lich.SetTextVariable("RAISE", Pct(RaiseChanceBonus(hero)));
                        lich.SetTextVariable("BONES", Pct(LichSkeletonHealth));
                        label = SotorText.Rendered("sotor_myth_sb_lbl_lich");
                        value = lich.ToString();
                        break;
                    }
                    case UndeadKind.Lich:
                        return null;

                    case UndeadKind.LesserLich:
                    case UndeadKind.Skeleton:
                    {
                        var body = SotorText.GetObject("sotor_myth_sb_val_skeleton");
                        body.SetTextVariable("HEALTH", Pct(RaisedHealth));
                        body.SetTextVariable("PHYS", Pct(RaisedPhysicalResist));
                        label = SotorText.Rendered("sotor_myth_sb_lbl_skeleton");
                        value = body.ToString();
                        break;
                    }
                    default:
                    {
                        if (!GiftTier(hero, kind, out int tier, out bool halved)) return null;
                        if (!VampireGifts(kind, tier, halved, out VampireGift gift)) return null;

                        var blood = SotorText.GetObject("sotor_vp2_sb_val_vampire");
                        void Pair(string name, float night)
                        {
                            blood.SetTextVariable(name, Pct(night * DayShare));
                            blood.SetTextVariable(name + "_N", Pct(night));
                        }
                        Pair("RUN", gift.Run);
                        Pair("SWING", gift.Swing);
                        Pair("DMG", gift.Damage);
                        Pair("WARD", gift.Ward);
                        label = SotorText.Rendered("sotor_vp2_sb_lbl_vampire");
                        value = blood.ToString();
                        break;
                    }
                }
                var rows = new System.Collections.Generic.List<string[]> { new[] { label, KeepParts(value) } };

                if (kind == UndeadKind.LesserLich)
                {
                    var lich = SotorText.GetObject("sotor_myth_sb_val_lich");
                    lich.SetTextVariable("WINDS", Pct(LichWindsFactor - 1f));
                    lich.SetTextVariable("RAISE", Pct(RaiseChanceBonus(hero)));
                    lich.SetTextVariable("BONES", Pct(LichSkeletonHealth));
                    rows.Add(new[] { SotorText.Rendered("sotor_myth_sb_lbl_lich"), KeepParts(lich.ToString()) });
                }

                float perSecond = SotorMythicGiftsMissionLogic.BattleWindsPerSecond(hero);
                if (perSecond > 0f)
                {
                    var tier = SotorText.GetObject("sotor_myth_sb_val_battle_winds");
                    tier.SetTextVariable("WINDS", ((int)Math.Round(perSecond)).ToString());
                    string tierLabel = perSecond > SotorMythicGiftsMissionLogic.RisenWindsPerSecond
                        ? "sotor_myth_sb_lbl_legendary_caster" : "sotor_myth_sb_lbl_elite_caster";
                    rows.Add(new[] { SotorText.Rendered(tierLabel), KeepParts(tier.ToString()) });
                }

                int slots = SotorPowers.Slots(hero);
                if (slots > 1)
                {
                    var powers = SotorText.GetObject("sotor_myth_sb_val_powers");
                    powers.SetTextVariable("COUNT", slots);
                    rows.Add(new[] { SotorText.Rendered("sotor_myth_sb_lbl_powers"), powers.ToString() });
                }
                if (TakesUndeadWeakness(hero))
                {
                    var undead = SotorText.GetObject("sotor_myth_sb_val_undead");
                    undead.SetTextVariable("HOLY", Pct(UndeadHolyWeakness));
                    undead.SetTextVariable("FIRE", Pct(UndeadFireWeakness));
                    rows.Add(new[] { SotorText.Rendered("sotor_myth_sb_lbl_undead"), KeepParts(undead.ToString()) });
                }
                return rows.ToArray();
            }
            catch
            {
                return null;
            }
        }

        private static int Pct(float share) => (int)Math.Round(share * 100f, MidpointRounding.AwayFromZero);

        private static string KeepParts(string value)
        {
            string[] parts = value.Split(new[] { " · " }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Replace(' ', ' ');
            return string.Join(" · ", parts);
        }

        public static bool IsFallImmune(Agent agent) => agent != null && VampireGifts(agent, out VampireGift _);

        public static void AddInnateResist(Agent victim, float[] resistByType)
        {
            if (victim == null || resistByType == null || !victim.IsHuman) return;
            try
            {
                float ward = Ward(victim);
                if (ward > 0f) resistByType[(int)DamageType.All] += ward;
                if (KindOf(victim) != UndeadKind.None)
                {
                    resistByType[(int)DamageType.Holy] -= UndeadHolyWeakness;
                    resistByType[(int)DamageType.Fire] -= UndeadFireWeakness;
                }
                if (CampaignOn && SotorUndeadLordsBehavior.IsUndeadAgent(victim))
                {
                    resistByType[(int)DamageType.Physical] += RaisedPhysicalResist;
                }
                if (IsVampireTroop(victim))
                {
                    resistByType[(int)DamageType.Physical] += TroopPhysicalResist(victim.Character);
                    resistByType[(int)DamageType.Holy] -= TroopHolyWeakness;
                }
            }
            catch
            {

            }
        }

        public static float SpellFactor(Agent victim, DamageType type)
        {
            if (IsVampireTroop(victim))
            {
                if (type == DamageType.Physical) return 1f - TroopPhysicalResist(victim.Character);
                if (type == DamageType.Holy) return 1f + TroopHolyWeakness;
                return 1f;
            }
            float factor = 1f;
            if (KindOf(victim) != UndeadKind.None)
            {
                if (type == DamageType.Holy) factor += UndeadHolyWeakness;
                else if (type == DamageType.Fire) factor += UndeadFireWeakness;
            }

            if (type == DamageType.Physical && CampaignOn && SotorUndeadLordsBehavior.IsUndeadAgent(victim)) factor *= 1f - RaisedPhysicalResist;
            return factor;
        }

        public const float UndeadHolyWeakness = 0.5f, UndeadFireWeakness = 0.25f;

        private static bool IsUndeadPlayer(Agent agent) => IsLichAgent(agent) || PlayerBloodTier(agent) > 0;

        public static bool TakesUndeadWeakness(Hero hero) => KindOf(hero) != UndeadKind.None;

        public const float LichWindsFactor = 1.5f;

        public static bool HasLichGifts(Hero hero) =>
            hero != null && (SotorMythicPathBehavior.IsLich(hero) || (hero.StringId == SotorMentorHeroes.ServantId && SotorServantCompanion.IsLesserLich));

        public static bool HasLichGiftsAgent(Agent agent)
        {
            if (!CampaignOn) return false;
            Hero h = HeroOf(agent);
            return h != null && HasLichGifts(h);
        }

        public static float MaxWindsFactor(Hero hero)
        {
            if (hero == null || !CampaignOn) return 1f;
            if (HasLichGifts(hero)) return LichWindsFactor;
            if (IsLichId(hero.StringId)) return LichWindsFactor;

            if (hero.StringId == SotorMentorHeroes.CalibanId) return LichWindsFactor;
            return 1f;
        }

        public static float RegenFactor(Hero hero) => hero != null && CampaignOn && HasLichGifts(hero) ? 1.5f : 1f;

        public static bool NoArmourPenalty(Hero hero)
        {
            if (hero == null || !CampaignOn) return false;
            if (SotorMythicPathBehavior.IsVampire(hero)) return true;
            UndeadKind kind = KindOf(hero);
            return kind == UndeadKind.AncientVampire || kind == UndeadKind.Vampire;
        }

        public static float RaiseChanceBonus(Hero hero) => hero != null && CampaignOn && HasLichGifts(hero) ? 0.10f : 0f;

        public const float LichSkeletonAddBack = 0.75f;

        public const float LichSkeletonHealth = 0.15f;

        public const float PhylacteryHealBonus = 1f;
        public const float PhylacteryHealReach = 100f;

        public static float PhylacteryHealFactor(Hero hero)
        {
            if (hero == null || !CampaignOn || !SotorMythicPathBehavior.IsLich(hero)) return 0f;
            string id = SotorMythicPathBehavior.Current?.SanctumId;
            Settlement sanctum = string.IsNullOrEmpty(id) ? null : Settlement.Find(id);
            MobileParty party = hero.PartyBelongedTo;
            if (sanctum == null || party == null) return 0f;
            float d = party.CurrentSettlement == sanctum ? 0f : party.Position.ToVec2().Distance(sanctum.GetPosition2D);
            return d >= PhylacteryHealReach ? 0f : PhylacteryHealBonus * (1f - d / PhylacteryHealReach);
        }
    }

    public class SotorMythicGiftsMissionLogic : MissionLogic
    {

        private readonly HashSet<int> _sneakVictims = new HashSet<int>();
        private float _shakeRadius = 10f;

        private readonly List<Agent> _shrugOff = new List<Agent>();

        public override void OnAgentAlarmedStateChanged(Agent agent, Agent.AIStateFlag flag)
        {
            try
            {
                if (agent == null || Mission == null || Mission.Mode != MissionMode.Stealth) return;
                if ((flag & Agent.AIStateFlag.AlarmStateMask) != Agent.AIStateFlag.Cautious) return;
                Agent main = Mission.MainAgent;
                int tier = SotorMythicGifts.PlayerBloodTier(main);
                if (tier <= 0 || !agent.IsActive() || !agent.IsHuman || !agent.IsEnemyOf(main)) return;
                float chance = Math.Min(0.40f, 0.05f * tier) + (SotorMythicGifts.IsVampireNight ? 0.10f : 0f);
                if (MBRandom.RandomFloat < chance) _shrugOff.Add(agent);
            }
            catch
            {

            }
        }

        private const float KitDelay = 2f;
        internal const float LichWindsPerSecond = 3f, RisenWindsPerSecond = 1f;

        public static float BattleWindsPerSecond(Hero hero)
        {
            if (hero == null) return 0f;
            if (SotorMythicGifts.IsLichId(hero.StringId) || hero.StringId == SotorMentorHeroes.CalibanId) return LichWindsPerSecond;
            if (hero == Hero.MainHero && SotorMythicPathBehavior.IsLich(hero)) return RisenWindsPerSecond;
            if (hero.StringId == SotorMentorHeroes.ServantId && SotorServantCompanion.IsLesserLich) return RisenWindsPerSecond;
            if (hero.StringId == SotorMentorHeroes.CountessId) return RisenWindsPerSecond;
            return 0f;
        }
        private readonly List<(Agent Agent, float At)> _kitPending = new List<(Agent, float)>();
        private readonly List<AbilitySystem.Missions.SotorElderFury> _elderFuries = new List<AbilitySystem.Missions.SotorElderFury>();
        private readonly List<AbilitySystem.Missions.SotorSparFury> _rowanFuries = new List<AbilitySystem.Missions.SotorSparFury>();
        private float _lichWindsIn = 1f;

        private static bool WantsKit(Hero hero)
        {
            if (hero == null) return false;
            if (hero.StringId == SotorMentorDialogs.VampireId || hero.StringId == SotorMentorHeroes.CountessId) return SotorBloodEnd.IsYours(hero);

            if (hero.StringId == SotorMentorHeroes.ServantId) return SotorServantCompanion.Bound && SotorBloodEnd.IsYours(hero);
            return SotorMythicGifts.IsRowan(hero);
        }

        private void TickKits(float dt)
        {
            try
            {
                if (_kitPending.Count > 0 && Mission.Mode == MissionMode.Battle)
                {
                    float now = Mission.CurrentTime;
                    for (int i = _kitPending.Count - 1; i >= 0; i--)
                    {
                        if (now < _kitPending[i].At) continue;
                        Agent agent = _kitPending[i].Agent;
                        _kitPending.RemoveAt(i);
                        GiveKit(agent);
                    }
                }
                foreach (var fury in _elderFuries) fury?.Tick(Mission);
                foreach (var fury in _rowanFuries) fury?.Tick(Mission);
                TickLichWinds(dt);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic gifts: the heroes' battle kit failed ({ex.GetType().Name}): {ex.Message}");
                _kitPending.Clear();
            }
        }

        private void GiveKit(Agent agent)
        {
            if (agent == null || !agent.IsActive()) return;
            Hero hero = (agent.Character as CharacterObject)?.HeroObject;
            if (hero == null) return;
            if (hero.StringId == SotorMentorDialogs.VampireId)
            {
                if (AbilitySystem.Missions.SotorElderFury.For(agent) != null) return;
                var fury = AbilitySystem.Missions.SotorElderFury.Empower(agent, "riding with you");
                if (fury != null) _elderFuries.Add(fury);
            }
            else if (hero.StringId == SotorMentorHeroes.CountessId)
            {
                if (Mission.GetMissionBehavior<AbilitySystem.Missions.SotorBloodKeepSiegeController>() != null) return;
                if (AbilitySystem.Missions.SotorApprenticeCaster.MaxWindsFor(agent) > 0f) return;
                AbilitySystem.Missions.SotorBloodKeepMission.ArmCountessWithYou(agent);
            }
            else if (SotorMythicGifts.IsRowan(hero))
            {
                if (AbilitySystem.Missions.SotorSparFury.For(agent) != null) return;
                var fury = AbilitySystem.Missions.SotorSparFury.GiveInBattle(agent, "battle");
                if (fury != null) _rowanFuries.Add(fury);
            }
            else if (hero.StringId == SotorMentorHeroes.ServantId)
            {

                if (AbilitySystem.Missions.SotorApprenticeCaster.MaxWindsFor(agent) > 0f) return;
                try
                {
                    float pool = hero.GetExtendedInfo() != null ? hero.GetMaxWindsOfMagic() : 0f;
                    var extra = new List<string> { SotorNecromanticChampionHelper.AbilityId, SotorMythicPowers.BlastOfAgonyId };
                    bool casts = AbilitySystem.Missions.SotorApprenticeCaster.EquipSchool(agent, SotorLores.LoreOfNecromancy, SpellCastingLevel.Master, extra, pool);
                    if (!casts) return;
                    SotorNecromanticChampionHelper.SetPiecesFor(agent, SotorRogueNecromancer.ChampionPieces);
                    if (hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
                    SotorLog.Info($"Mythic gifts: {hero.Name} rides with you: Necromancy at Master, his champion, Blast of Agony; {pool:0} Winds.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Mythic gifts: the servant lich's magic failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private void TickLichWinds(float dt)
        {
            _lichWindsIn -= dt;
            if (_lichWindsIn > 0f) return;
            _lichWindsIn = 1f;
            if (Campaign.Current == null) return;
            bool duel = Mission.GetMissionBehavior<AbilitySystem.Missions.SotorGravemootDuel>() != null;
            bool siege = Mission.GetMissionBehavior<AbilitySystem.Missions.SotorBloodKeepSiegeController>() != null;
            HashSet<Hero> done = null;
            foreach (Agent a in Mission.Agents)
            {

                if (a == null || !a.IsActive() || !a.IsHuman || a.Character == null) continue;
                Hero hero = (a.Character as CharacterObject)?.HeroObject;
                if (hero == null) continue;
                float rate = BattleWindsPerSecond(hero);
                if (rate <= 0f) continue;
                if (duel && hero.StringId == SotorMentorHeroes.VeiledLichId) continue;
                if (siege && hero.StringId == SotorMentorHeroes.CountessId) continue;
                if (done == null) done = new HashSet<Hero>();
                if (!done.Add(hero) || hero.GetExtendedInfo() == null) continue;
                float room = hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic();
                if (room > 0f) hero.AddWindsOfMagic(Math.Min(room, rate));
            }
        }

        public override void OnMissionTick(float dt)
        {
            TickKits(dt);
            if (_shrugOff.Count == 0) return;
            try
            {
                foreach (Agent a in _shrugOff)
                {
                    if (a != null && a.IsActive() && (a.AIStateFlags & Agent.AIStateFlag.AlarmStateMask) == Agent.AIStateFlag.Cautious)
                        a.SetAlarmState(Agent.AIStateFlag.None);
                }
            }
            catch
            {

            }
            _shrugOff.Clear();
        }

        public override void OnScoreHit(Agent affectedAgent, Agent affectorAgent, WeaponComponentData attackerWeapon, bool isBlocked,
            bool isSiegeEngineHit, in Blow blow, in AttackCollisionData collisionData, float damagedHp, float hitDistance, float shotDifficulty)
        {
            try
            {
                if (affectedAgent != null && affectorAgent != null && affectorAgent.IsMainAgent && collisionData.IsSneakAttack)
                    _sneakVictims.Add(affectedAgent.Index);
            }
            catch
            {

            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            try
            {

                foreach (var fury in _elderFuries) fury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
                foreach (var fury in _rowanFuries) fury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);

                if (affectedAgent != null && agentState == AgentState.Unconscious && affectedAgent.Character is CharacterObject fallen
                    && fallen.IsHero && fallen.HeroObject == Hero.MainHero)
                    SotorLichDeath.OnMainAgentDown(affectedAgent, affectorAgent, blow);
                if (affectedAgent == null || affectorAgent == null || !affectedAgent.IsHuman || affectorAgent == affectedAgent) return;
                if (agentState != AgentState.Killed && agentState != AgentState.Unconscious) return;
                if (!affectedAgent.IsEnemyOf(affectorAgent)) return;
                bool stealth = _sneakVictims.Remove(affectedAgent.Index);

                float heal = SotorMythicGifts.KillHeal(affectorAgent, stealth);
                if (heal > 0f && affectorAgent.IsActive() && affectorAgent.Health < affectorAgent.HealthLimit)
                    affectorAgent.Health = Math.Min(affectorAgent.HealthLimit, affectorAgent.Health + heal);

                if (affectorAgent.IsMainAgent && Campaign.Current != null)
                    SotorMythicPathBehavior.Current?.OnHuntKill(stealth);

                if (SotorMythicGifts.HasLichGiftsAgent(affectorAgent))
                {
                    foreach (Agent a in Mission.Agents)
                    {
                        if (a == null || !a.IsActive() || !a.IsHuman || !a.IsEnemyOf(affectorAgent) || a.Character == null) continue;
                        if (SkeletonUpkeep.IsSkeletonChar(a.Character as CharacterObject) || SotorSpectralDead.IsSpectral(a.Character)) continue;
                        if (a.Position.DistanceSquared(affectedAgent.Position) > _shakeRadius * _shakeRadius) continue;
                        a.ChangeMorale(-4f);
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic gifts: a kill's gifts failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            try
            {
                if (agent == null || !agent.IsHuman || Campaign.Current == null) return;

                if (WantsKit((agent.Character as CharacterObject)?.HeroObject)) _kitPending.Add((agent, Mission.CurrentTime + KitDelay));
                float factor = 1f;
                if (SotorUndeadLordsBehavior.IsUndeadAgent(agent)) factor = 1f + SotorMythicGifts.RaisedHealth;

                else if ((SotorMythicPathBehavior.IsLich(Hero.MainHero) || SotorServantCompanion.WithYou) && agent.Team != null && agent.Team.IsPlayerTeam
                         && SkeletonUpkeep.IsSkeletonChar(agent.Character as CharacterObject)) factor = 1f + SotorMythicGifts.LichSkeletonHealth;
                if (factor > 1f)
                {
                    agent.BaseHealthLimit *= factor;
                    agent.HealthLimit *= factor;
                    agent.Health = agent.HealthLimit;
                }
            }
            catch
            {

            }
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch]
    public static class SotorVampireFallPatch
    {
        public static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(typeof(Mission), "FallDamageCallback");

        public static bool Prefix(Agent victim)
        {
            try
            {
                return !SotorMythicGifts.IsFallImmune(victim);
            }
            catch
            {
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.GameComponents.DefaultPartyHealingModel), "GetDailyHealingHpForHeroes")]
    public static class SotorLichPhylacteryHealPatch
    {
        public static void Postfix(ref ExplainedNumber __result, PartyBase party, bool isPrisoners)
        {
            try
            {
                if (isPrisoners || party == null || party != PartyBase.MainParty) return;
                float factor = SotorMythicGifts.PhylacteryHealFactor(Hero.MainHero);
                if (factor > 0.005f) __result.AddFactor(factor, SotorText.GetObject("sotor_myth_heal_phylactery"));
            }
            catch
            {

            }
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.CampaignBehaviors.BanditSpawnCampaignBehavior), "SelectANonInfestedHideoutOfSameCultureByWeight")]
    public static class SotorSanctumNoBanditsPatch
    {
        public static void Postfix(ref TaleWorlds.CampaignSystem.Settlements.Hideout __result)
        {
            try
            {
                if (__result != null && SotorMythicMenus.IsSanctum(__result.Settlement)) __result = null;

                if (__result != null && SotorBloodKeep.IsBloodKeep(__result.Settlement)) __result = null;
            }
            catch
            {

            }
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.GameComponents.DefaultMarriageModel),
        nameof(TaleWorlds.CampaignSystem.GameComponents.DefaultMarriageModel.IsSuitableForMarriage))]
    public static class SotorLichNoMarriagePatch
    {
        public static void Postfix(Hero maidenOrSuitor, ref bool __result)
        {
            try
            {
                if (__result && SotorMythicPathBehavior.IsLich(maidenOrSuitor)) __result = false;

                if (__result && maidenOrSuitor != null && maidenOrSuitor.StringId == SotorMentorHeroes.ServantId) __result = false;

                if (__result && maidenOrSuitor != null && maidenOrSuitor != Hero.MainHero && IsSotorRace(maidenOrSuitor)
                    && maidenOrSuitor != SotorBloodPath.Bride())
                    __result = false;
            }
            catch
            {

            }
        }

        private static string[] _raceNames;

        internal static bool IsSotorRace(Hero hero)
        {
            int race = hero?.CharacterObject?.Race ?? 0;
            if (race <= 0) return false;
            if (_raceNames == null) _raceNames = TaleWorlds.Core.FaceGen.GetRaceNames();
            return race < _raceNames.Length && _raceNames[race] != null && _raceNames[race].StartsWith("sotor_", StringComparison.Ordinal);
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.GameComponents.DefaultPartyMoraleModel),
        nameof(TaleWorlds.CampaignSystem.GameComponents.DefaultPartyMoraleModel.GetEffectivePartyMorale))]
    public static class SotorLichMoralePatch
    {
        public static void Postfix(MobileParty mobileParty, ref ExplainedNumber __result)
        {
            try
            {
                if (mobileParty == null || mobileParty != MobileParty.MainParty || !SotorMythicPathBehavior.IsLich(Hero.MainHero)) return;
                var roster = mobileParty.MemberRoster;
                int total = roster.TotalManCount, living = 0;
                if (total <= 0) return;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    if (e.Character == null || e.Character.IsHero) continue;
                    if (SkeletonUpkeep.IsSkeletonChar(e.Character) || SotorSpectralDead.IsSpectral(e.Character)) continue;
                    living += e.Number;
                }
                if (living <= 0) return;
                __result.Add(-15f * living / total, SotorText.GetObject("sotor_myth_morale_fear"));
            }
            catch
            {

            }
        }
    }
}
