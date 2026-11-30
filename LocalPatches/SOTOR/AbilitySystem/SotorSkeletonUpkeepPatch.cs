using System;
using HarmonyLib;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SOTOR.AbilitySystem
{

    internal static class SkeletonUpkeep
    {
        public const string SkeletonCultureId = "sotor_skeleton";

        public static bool IsSkeletonChar(CharacterObject c)
            => c?.Culture != null && c.Culture.StringId == SkeletonCultureId;

        public static bool IsNecromancerOnly(CharacterObject c)
            => IsSkeletonChar(c) || SotorRogueNecromancer.Is(c);

        public static bool EatsNothing(CharacterObject c)
            => IsSkeletonChar(c) || SotorRogueNecromancer.Is(c) || IsVampire(c) || SotorMythicHooks.IsUndeadCreature(c);

        private static int _vampireRace = int.MinValue;

        public static bool IsVampire(CharacterObject c)
        {
            if (c == null) return false;
            if (SotorMythicHooks.IsVampireTroop(c)) return true;
            if (_vampireRace == int.MinValue)
            {
                try { _vampireRace = TaleWorlds.Core.FaceGen.GetRaceOrDefault("sotor_vampire"); }
                catch { _vampireRace = -1; }
            }
            return _vampireRace > 0 && c.Race == _vampireRace;
        }

        public const float RecruitRateAlone = 0.4f;
        public const float RecruitRateStep = 0.2f;
        public const int UndeadForFullStep = 100;

        public static float RogueNecromancerRecruitRate(PartyBase party)
        {
            float rate = RecruitRateAlone;
            var roster = party?.MemberRoster;
            if (roster != null)
            {
                int undead = 0;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    var c = e.Character;
                    if (c == null) continue;
                    if (c.IsHero)
                    {
                        if (c.HeroObject?.GetExtendedInfo()?.HasLore(SotorLores.LoreOfNecromancy) == true) rate += RecruitRateStep;
                    }
                    else if (IsSkeletonChar(c)) undead += e.Number;
                    else if (SotorRogueNecromancer.Is(c)) rate += RecruitRateStep * e.Number;
                }
                rate += RecruitRateStep * Math.Min(1f, undead / (float)UndeadForFullStep);
            }
            return Math.Min(1f, rate);
        }

        public static bool PartyHasNecromancer(PartyBase party)
        {
            var roster = party?.MemberRoster;
            if (roster == null) return false;
            for (int i = 0; i < roster.Count; i++)
            {
                var hero = roster.GetElementCopyAtIndex(i).Character?.HeroObject;
                if (hero == null) continue;
                var info = hero.GetExtendedInfo();
                if (info == null || !info.HasLore(SotorLores.LoreOfNecromancy)) continue;
                if (info.HasSpell("SummonSkeleton") || info.HasSpell("GraveCall")) return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(DefaultPartyWageModel), nameof(DefaultPartyWageModel.GetTotalWage))]
    public static class SotorSkeletonWagePatch
    {
        private static void Postfix(MobileParty mobileParty, TroopRoster troopRoster, ref ExplainedNumber __result)
        {
            try
            {
                if (troopRoster == null) return;

                int skeletonWage = 0;
                for (int i = 0; i < troopRoster.Count; i++)
                {
                    var e = troopRoster.GetElementCopyAtIndex(i);
                    if (!SkeletonUpkeep.IsSkeletonChar(e.Character)) continue;

                    skeletonWage += e.Character.TroopWage * e.Number;
                }
                if (skeletonWage <= 0) return;

                __result.Add(-skeletonWage, SotorText.GetObject("sotor_explain_undead_no_wages"));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonWagePatch failed: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(DefaultPrisonerRecruitmentCalculationModel),
        nameof(DefaultPrisonerRecruitmentCalculationModel.IsPrisonerRecruitable))]
    public static class SotorSkeletonNotRecruitablePatch
    {
        private static void Postfix(PartyBase party, CharacterObject character, ref bool __result, ref int conformityNeeded)
        {

            if (!__result || !SkeletonUpkeep.IsSkeletonChar(character)) return;
            if (SkeletonUpkeep.PartyHasNecromancer(party)) return;
            __result = false;
            conformityNeeded = 0;
        }
    }

    [HarmonyPatch(typeof(DefaultPrisonerRecruitmentCalculationModel),
        nameof(DefaultPrisonerRecruitmentCalculationModel.CalculateRecruitableNumber))]
    public static class SotorSkeletonRecruitableCountPatch
    {
        private static void Postfix(PartyBase party, CharacterObject character, ref int __result)
        {
            if (__result == 0 || !SkeletonUpkeep.IsSkeletonChar(character)) return;
            if (SkeletonUpkeep.PartyHasNecromancer(party)) return;
            __result = 0;
        }
    }

    [HarmonyPatch(typeof(DefaultPrisonerRecruitmentCalculationModel),
        nameof(DefaultPrisonerRecruitmentCalculationModel.GetConformityChangePerHour))]
    public static class SotorRogueNecromancerRecruitRatePatch
    {
        private static void Postfix(PartyBase party, CharacterObject troopToBoost, ref ExplainedNumber __result)
        {
            try
            {
                if (!SotorRogueNecromancer.Is(troopToBoost)) return;
                float rate = SkeletonUpkeep.RogueNecromancerRecruitRate(party);
                if (rate < 1f) __result.AddFactor(rate - 1f);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"RogueNecromancerRecruitRate failed: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(DefaultRansomValueCalculationModel),
        nameof(DefaultRansomValueCalculationModel.PrisonerRansomValue))]
    public static class SotorSkeletonNoRansomPatch
    {
        private static void Postfix(CharacterObject prisoner, ref int __result)
        {
            if (__result != 0 && SkeletonUpkeep.IsSkeletonChar(prisoner)) __result = 0;
        }
    }

    [HarmonyPatch(typeof(DefaultPartySizeLimitModel), nameof(DefaultPartySizeLimitModel.GetPartyMemberSizeLimit))]
    public static class SotorSkeletonPartyWeightPatch
    {
        private static void Postfix(PartyBase party, ref ExplainedNumber __result)
        {
            try
            {
                if (party?.MemberRoster == null || party.MobileParty == null) return;

                float addBackPerSkeleton = BestNecromancerAddBack(party);
                if (addBackPerSkeleton <= 0f) return;

                int skeletonCount = 0;
                var roster = party.MemberRoster;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);

                    if (SkeletonUpkeep.IsSkeletonChar(e.Character) && !SotorSpectralDead.IsRiteUnit(e.Character))
                    {
                        skeletonCount += e.Number;
                    }
                }
                if (skeletonCount <= 0) return;

                __result.Add(skeletonCount * addBackPerSkeleton,
                    SotorText.GetObject("sotor_explain_undead_retinue"));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonPartyWeightPatch failed: {ex.Message}");
            }
        }

        private static float BestNecromancerAddBack(PartyBase party)
        {
            float best = 0f;
            var roster = party.MemberRoster;
            for (int i = 0; i < roster.Count; i++)
            {
                var hero = roster.GetElementCopyAtIndex(i).Character?.HeroObject;
                if (hero == null) continue;
                var info = hero.GetExtendedInfo();
                if (info == null || !info.HasLore(SotorLores.LoreOfNecromancy)) continue;

                int level = (int)SotorSpellcraftHelper.GetCastingLevel(hero);
                int levelsAboveEntry = level - (int)SpellCastingLevel.Entry;
                if (levelsAboveEntry <= 0) continue;

                float addBack = 0.2f * levelsAboveEntry;

                if (SotorMythicHooks.HasLichGifts(hero)) addBack = SotorMythicHooks.LichSkeletonAddBack;
                if (addBack > best) best = addBack;
            }
            return best;
        }
    }

    [HarmonyPatch(typeof(DefaultMobilePartyFoodConsumptionModel), nameof(DefaultMobilePartyFoodConsumptionModel.CalculateDailyBaseFoodConsumptionf))]
    public static class SotorSkeletonFoodPatch
    {
        private static void Postfix(MobileParty party, ref ExplainedNumber __result)
        {
            try
            {
                if (party?.Party?.MemberRoster == null) return;

                int skeletonCount = 0;
                var roster = party.Party.MemberRoster;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    if (SkeletonUpkeep.EatsNothing(e.Character))
                    {
                        skeletonCount += e.Number;
                    }
                }
                if (skeletonCount <= 0) return;

                float perMan = 1f / 20f;
                __result.Add(skeletonCount * perMan, SotorText.GetObject("sotor_explain_undead_no_food"));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonFoodPatch failed: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(DefaultSettlementFoodModel), nameof(DefaultSettlementFoodModel.CalculateTownFoodStocksChange))]
    public static class SotorSkeletonGarrisonFoodPatch
    {
        private static void Postfix(DefaultSettlementFoodModel __instance, Town town, ref ExplainedNumber __result)
        {
            try
            {
                var roster = town?.GarrisonParty?.MemberRoster;
                if (roster == null) return;

                int undead = 0;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    if (SkeletonUpkeep.EatsNothing(e.Character)) undead += e.Number;
                }
                if (undead <= 0) return;

                int perFood = __instance.NumberOfMenOnGarrisonToEatOneFood;
                if (perFood <= 0) return;
                __result.Add(undead / (float)perFood, SotorText.GetObject("sotor_explain_undead_no_food"));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SkeletonGarrisonFoodPatch failed: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(DefaultPartyDesertionModel), nameof(DefaultPartyDesertionModel.GetTroopsToDesert))]
    public static class SotorUndeadDesertLastPatch
    {

        public const float UndeadDesertionRate = 0.5f;

        private static void Postfix(MobileParty mobileParty, TroopRoster __result)
        {
            try
            {
                if (__result == null || __result.Count == 0 || mobileParty?.MemberRoster == null) return;
                if (!SkeletonUpkeep.PartyHasNecromancer(mobileParty.Party)) return;

                var roster = mobileParty.MemberRoster;
                int n = roster.Count;
                var lines = new SotorUndeadDesertion.Line[n];
                var total = new int[n];
                var wounded = new int[n];
                var chars = new CharacterObject[n];
                bool undeadPicked = false;

                for (int i = 0; i < n; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    chars[i] = e.Character;
                    lines[i] = new SotorUndeadDesertion.Line
                    {
                        Number = e.Number,
                        Wounded = e.WoundedNumber,
                        IsHero = e.Character == null || e.Character.IsHero,
                        IsUndead = SkeletonUpkeep.IsSkeletonChar(e.Character),
                    };
                    int idx = e.Character != null ? __result.FindIndexOfTroop(e.Character) : -1;
                    if (idx < 0) continue;
                    var d = __result.GetElementCopyAtIndex(idx);
                    total[i] = d.Number;
                    wounded[i] = d.WoundedNumber;
                    if (lines[i].IsUndead && d.Number > 0) undeadPicked = true;
                }
                if (!undeadPicked) return;

                int before = __result.TotalManCount;
                int spared = SotorUndeadDesertion.Rebalance(lines, total, wounded, UndeadDesertionRate);

                for (int i = 0; i < n; i++)
                {
                    if (chars[i] == null) continue;
                    int idx = __result.FindIndexOfTroop(chars[i]);
                    int curTotal = 0, curWounded = 0;
                    if (idx >= 0)
                    {
                        var d = __result.GetElementCopyAtIndex(idx);
                        curTotal = d.Number;
                        curWounded = d.WoundedNumber;
                    }
                    int dTotal = total[i] - curTotal;
                    int dWounded = wounded[i] - curWounded;
                    if (dTotal != 0 || dWounded != 0)
                    {
                        __result.AddToCounts(chars[i], dTotal, false, dWounded);
                    }
                }

                string line = $"UndeadDesertion: {mobileParty.Name} - {before} picked to desert, {spared} undead spared, "
                              + $"{__result.TotalManCount} leave instead.";
                if (mobileParty == MobileParty.MainParty) SotorLog.Info(line);
                else SotorLog.Debug(line);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"UndeadDesertLastPatch failed: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.CampaignBehaviors.GarrisonTroopsCampaignBehavior), "LeaveTroopsToGarrison")]
    public static class SotorGarrisonLivingFirstScope
    {

        internal static MobileParty LeavingParty;
        internal static int Redrawn;

        private static void Prefix(MobileParty mobileParty)
        {
            LeavingParty = mobileParty != null && SkeletonUpkeep.PartyHasNecromancer(mobileParty.Party) ? mobileParty : null;
            Redrawn = 0;
        }

        private static void Finalizer(MobileParty mobileParty, Settlement settlement)
        {
            if (LeavingParty != null && Redrawn > 0)
            {
                SotorLog.Debug($"GarrisonLivingFirst: {mobileParty?.Name} kept {Redrawn} undead, left living men in {settlement?.Name} instead.");
            }
            LeavingParty = null;
            Redrawn = 0;
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.CampaignBehaviors.GarrisonTroopsCampaignBehavior), "GetASuitableCharacterFromPartyRosterByWeight")]
    public static class SotorGarrisonLivingFirstPick
    {
        private static void Postfix(TroopRoster troopRoster, bool archersAreHighPriority, ref CharacterObject __result)
        {
            try
            {
                var party = SotorGarrisonLivingFirstScope.LeavingParty;
                if (party == null || __result == null || troopRoster != party.MemberRoster) return;
                if (!SkeletonUpkeep.IsSkeletonChar(__result)) return;

                var living = new System.Collections.Generic.List<(CharacterObject, float)>();
                for (int i = 0; i < troopRoster.Count; i++)
                {
                    var e = troopRoster.GetElementCopyAtIndex(i);
                    if (e.Character == null || e.Character.IsHero || e.Number <= 0) continue;
                    if (SkeletonUpkeep.IsSkeletonChar(e.Character)) continue;
                    living.Add((e.Character, archersAreHighPriority && e.Character.IsRanged ? e.Number * 4 : e.Number));
                }
                if (living.Count == 0) return;

                __result = MBRandom.ChooseWeighted(living);
                SotorGarrisonLivingFirstScope.Redrawn++;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"GarrisonLivingFirstPick failed: {ex.Message}");
            }
        }
    }
}
