using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helpers;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.CampaignBehaviors.AiBehaviors;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace SOTOR.AbilitySystem
{

    public static class SotorRestlessDeadPatches
    {
        private static readonly HashSet<MethodInfo> _hooked = new HashSet<MethodInfo>();

        [ThreadStatic] private static int _speedDepth;
        [ThreadStatic] private static int _finalSpeedDepth;

        public const float NightBonus = 0f;

        public const float TerrainShrug = 0.5f;

        public static void Ensure()
        {
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            HookEverywhere(harmony, typeof(DefaultBanditDensityModel), "GetMaxSupportedNumberOfLootersForClan",
                Campaign.Current?.Models?.BanditDensityModel, null, nameof(NoLooterSpawnPostfix));
            HookEverywhere(harmony, typeof(DefaultPartySpeedCalculatingModel), "CalculateBaseSpeed",
                Campaign.Current?.Models?.PartySpeedCalculatingModel, nameof(SpeedPrefix), nameof(TirelessBasePostfix));
            HookEverywhere(harmony, typeof(DefaultPartySpeedCalculatingModel), "CalculateFinalSpeed",
                Campaign.Current?.Models?.PartySpeedCalculatingModel, nameof(FinalSpeedPrefix), nameof(TirelessFinalPostfix));
            HookEverywhere(harmony, typeof(DefaultMobilePartyAIModel), "GetBestInitiativeBehavior",
                Campaign.Current?.Models?.MobilePartyAIModel, null, nameof(PickFightsPostfix));

            HookEverywhere(harmony, typeof(DefaultMilitaryPowerModel), "GetPowerOfParty",
                Campaign.Current?.Models?.MilitaryPowerModel, nameof(PowerPrefix), nameof(NecromancerStrengthPostfix));
            HookPrefix(harmony, typeof(BanditSpawnCampaignBehavior), "IsBanditFaction", nameof(NotAHideoutClanPrefix));
            HookPrefix(harmony, typeof(BanditSpawnCampaignBehavior), "OnHomeHideoutChanged", nameof(NoOldHideoutPrefix));
            HookPrefix(harmony, typeof(AiVisitSettlementBehavior), "CalculateVisitHideoutScoresForBanditParty", nameof(NoNecromancerVisitsPrefix));
            Type rotLeave = AccessTools.TypeByName("ROT.CampaignBehaviors.ROTBanditLeaveHideouts");
            if (rotLeave != null) HookPrefix(harmony, rotLeave, "OnHourlyTickParty", nameof(RotLeavesOurGarrisonsPrefix));
        }

        private static bool NotAHideoutClanPrefix(Clan clan, ref bool __result)
        {
            try
            {
                if (clan == null || clan != SotorRestlessDeadBehavior.RestlessClan) return true;
                __result = false;
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static bool NoOldHideoutPrefix(BanditPartyComponent banditPartyComponent, Hideout oldHomeHideout)
        {
            try
            {
                return oldHomeHideout?.Settlement != null && banditPartyComponent?.HomeSettlement != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool NoNecromancerVisitsPrefix(MobileParty mobileParty)
        {
            try
            {
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan == null || mobileParty == null || mobileParty.ActualClan != clan) return true;
                return !SotorRestlessDeadBehavior.HasRogueNecromancer(mobileParty);
            }
            catch
            {
                return true;
            }
        }

        private static bool RotLeavesOurGarrisonsPrefix(MobileParty party)
        {
            try
            {
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                return clan == null || party == null || party.ActualClan != clan;
            }
            catch
            {
                return true;
            }
        }

        private static void HookPrefix(Harmony harmony, Type type, string name, string prefixName)
        {
            try
            {
                var prefix = new HarmonyMethod(typeof(SotorRestlessDeadPatches).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic));
                Hook(harmony, AccessTools.Method(type, name), prefix, null, $"{type.Name}.{name}");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Restless Dead patches: {name} hook failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        [ThreadStatic] private static int _powerDepth;

        private static void PowerPrefix() => _powerDepth++;

        private static void NecromancerStrengthPostfix(object[] __args, ref float __result)
        {
            _powerDepth--;
            if (_powerDepth > 0) return;
            _powerDepth = 0;
            try
            {
                if (__result <= 0f || __args == null || __args.Length < 3) return;
                if (!(__args[2] is MapEvent.PowerCalculationContext context) || context != MapEvent.PowerCalculationContext.Estimated) return;
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                MobileParty party = (__args[0] as PartyBase)?.MobileParty;
                if (clan == null || party == null || party.ActualClan != clan) return;
                CharacterObject necromancer = SotorRogueNecromancer.Troop;
                var roster = party.MemberRoster;
                if (necromancer == null || roster == null) return;
                int idx = roster.FindIndexOfTroop(necromancer);
                if (idx < 0) return;
                var lead = roster.GetElementCopyAtIndex(idx);
                if (lead.Number - lead.WoundedNumber <= 0) return;
                int undead = 0, total = 0;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    int healthy = e.Number - e.WoundedNumber;
                    if (healthy <= 0) continue;
                    total += healthy;
                    if (SkeletonUpkeep.IsSkeletonChar(e.Character)) undead += healthy;
                }
                if (total <= 0 || undead <= 0) return;
                __result *= 1f + SotorRogueNecromancerSimPatch.UndeadHitBonus * undead / total;
            }
            catch
            {

            }
        }

        public const float AttackAtStrength = 1.2f;

        private static void PickFightsPostfix(MobileParty mobileParty, ref AiBehavior bestInitiativeBehavior,
            ref MobileParty bestInitiativeTargetParty, ref float bestInitiativeBehaviorScore)
        {
            try
            {
                if (bestInitiativeBehavior != AiBehavior.EngageParty || mobileParty == null) return;
                MobileParty target = bestInitiativeTargetParty;
                if (target == null || target.MapEvent != null) return;
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan == null || mobileParty.ActualClan != clan) return;

                if (target == MobileParty.MainParty && CampaignBehaviors.SotorBarrowRitesBehavior.KnownToTheDead())
                {
                    bestInitiativeBehavior = AiBehavior.None;
                    bestInitiativeTargetParty = null;
                    bestInitiativeBehaviorScore = 0f;
                    return;
                }
                float theirs = target.Army != null && (target.AttachedTo != null || target.Army.LeaderParty == target)
                    ? target.Army.EstimatedStrength : target.Party.EstimatedStrength;
                if (mobileParty.Party.EstimatedStrength >= AttackAtStrength * theirs) return;
                bestInitiativeBehavior = AiBehavior.None;
                bestInitiativeTargetParty = null;
                bestInitiativeBehaviorScore = 0f;
            }
            catch
            {

            }
        }

        private static void HookEverywhere(Harmony harmony, Type nativeType, string name, object installed, string prefixName, string postfixName)
        {
            try
            {
                var prefix = prefixName == null ? null : new HarmonyMethod(typeof(SotorRestlessDeadPatches)
                    .GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic));
                var postfix = new HarmonyMethod(typeof(SotorRestlessDeadPatches)
                    .GetMethod(postfixName, BindingFlags.Static | BindingFlags.NonPublic));
                MethodInfo native = AccessTools.Method(nativeType, name);
                Hook(harmony, native, prefix, postfix, $"{nativeType.Name}.{name}");
                if (installed == null || native == null) return;
                Type[] types = native.GetParameters().Select(p => p.ParameterType).ToArray();
                MethodInfo target = installed.GetType().GetMethod(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, types, null);
                if (target != null && target != native && !target.IsAbstract)
                {
                    Hook(harmony, target, prefix, postfix, $"{installed.GetType().FullName}.{name}");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Restless Dead patches: {name} hook failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        private static void Hook(Harmony harmony, MethodInfo target, HarmonyMethod prefix, HarmonyMethod postfix, string what)
        {
            if (target == null)
            {
                SotorLog.Warn($"Restless Dead patches: {what} not found - not applied there.");
                return;
            }
            lock (_hooked)
            {
                if (!_hooked.Add(target)) return;
            }
            harmony.Patch(target, prefix: prefix, postfix: postfix);
            SotorLog.Info($"Restless Dead patches: hooked {what}.");
        }

        private static void NoLooterSpawnPostfix(object[] __args, ref int __result)
        {
            try
            {
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan != null && __args != null && __args.Length > 0 && __args[0] == clan) __result = 0;
            }
            catch
            {

            }
        }

        private static void SpeedPrefix() => _speedDepth++;

        private static void TirelessBasePostfix(object[] __args, ref ExplainedNumber __result)
        {
            _speedDepth--;
            if (_speedDepth > 0) return;
            _speedDepth = 0;
            try
            {
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan == null || __args == null || __args.Length < 4) return;
                if (!(__args[0] is MobileParty party) || party.ActualClan != clan) return;
                float back = 0f;
                int men = party.MemberRoster.TotalManCount + (__args[2] is int foot ? foot : 0) + (__args[3] is int horse ? horse : 0);
                int limit = party.Party.PartySizeLimit;
                if (limit > 0 && men > limit)
                {
                    back -= 1f / ((float)men / limit) - 1f;
                }
                if (party.Morale < 30f)
                {
                    back += 0.1f * (1f - party.Morale / 30f);
                }
                if (back > 0f) __result.AddFactor(back);
            }
            catch
            {

            }
        }

        private static void FinalSpeedPrefix() => _finalSpeedDepth++;

        private static void TirelessFinalPostfix(object[] __args, ref ExplainedNumber __result)
        {
            _finalSpeedDepth--;
            if (_finalSpeedDepth > 0) return;
            _finalSpeedDepth = 0;
            try
            {
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan == null || __args == null || __args.Length < 1) return;
                if (!(__args[0] is MobileParty party) || party.ActualClan != clan || party.IsCurrentlyAtSea) return;
                float back = 0f;
                TerrainType terrain = Campaign.Current.MapSceneWrapper.GetFaceTerrainType(party.CurrentNavigationFace);
                if (terrain == TerrainType.Forest)
                {
                    back += 0.3f * TerrainShrug;
                }
                else if (terrain == TerrainType.Water || terrain == TerrainType.River || terrain == TerrainType.UnderBridge
                         || terrain == TerrainType.Bridge || terrain == TerrainType.Fording)
                {
                    back += 0.3f * TerrainShrug;
                }
                else if ((terrain == TerrainType.Desert || terrain == TerrainType.Dune)
                         && !PartyBaseHelper.HasFeat(party.Party, DefaultCulturalFeats.AseraiDesertFeat))
                {
                    back += 0.1f * TerrainShrug;
                }
                var weather = Campaign.Current.Models.MapWeatherModel.GetWeatherEventInPosition(party.Position.ToVec2());
                if (weather == MapWeatherModel.WeatherEvent.Snowy || weather == MapWeatherModel.WeatherEvent.Blizzard)
                {
                    back += 0.1f * TerrainShrug;
                }
                if (Campaign.Current.IsNight)
                {
                    back += 0.25f + NightBonus;
                }
                if (back > 0f) __result.AddFactor(back);
            }
            catch
            {

            }
        }

        private static int SignatureCheckDensity(DefaultBanditDensityModel m, Clan c) => m.GetMaxSupportedNumberOfLootersForClan(c);
        private static ExplainedNumber SignatureCheckSpeed(DefaultPartySpeedCalculatingModel m, MobileParty p) => m.CalculateBaseSpeed(p, false, 0, 0);
        private static ExplainedNumber SignatureCheckFinalSpeed(DefaultPartySpeedCalculatingModel m, MobileParty p, ExplainedNumber e) => m.CalculateFinalSpeed(p, e);
        private static float SignatureCheckPower(DefaultMilitaryPowerModel m, PartyBase p) =>
            m.GetPowerOfParty(p, BattleSideEnum.Defender, MapEvent.PowerCalculationContext.Estimated);
        private static void SignatureCheckInitiative(DefaultMobilePartyAIModel m, MobileParty p)
        {
            m.GetBestInitiativeBehavior(p, out AiBehavior bestInitiativeBehavior, out MobileParty bestInitiativeTargetParty,
                out float bestInitiativeBehaviorScore, out var averageEnemyVec);
        }
    }

#if BL13 || BL14
    [HarmonyPatch(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.SimulateHit),
        new[] { typeof(CharacterObject), typeof(CharacterObject), typeof(PartyBase), typeof(PartyBase), typeof(float),
                typeof(MapEvent), typeof(float), typeof(float) })]
#else

    [HarmonyPatch(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.SimulateHit),
        new[] { typeof(CharacterObject), typeof(CharacterObject), typeof(PartyBase), typeof(PartyBase), typeof(float),
                typeof(MapEvent), typeof(BattleEnvironment), typeof(float), typeof(float) })]
#endif
    public static class SotorRogueNecromancerSimPatch
    {

        public const float UndeadHitBonus = 0.20f;

        public static void Postfix(CharacterObject strikerTroop, PartyBase strikerParty, ref ExplainedNumber __result)
        {
            try
            {
                if (!SkeletonUpkeep.IsSkeletonChar(strikerTroop)) return;
                CharacterObject necromancer = SotorRogueNecromancer.Troop;
                if (necromancer == null || !HasOne(strikerParty?.MapEventSide, necromancer)) return;
                __result.AddFactor(UndeadHitBonus);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SotorRogueNecromancerSimPatch failed: {ex.Message}");
            }
        }

        private static bool HasOne(MapEventSide side, CharacterObject troop)
        {
            if (side == null) return false;
            foreach (MapEventParty p in side.Parties)
            {
                var roster = p?.Party?.MemberRoster;
                if (roster == null) continue;
                int idx = roster.FindIndexOfTroop(troop);
                if (idx < 0) continue;
                var e = roster.GetElementCopyAtIndex(idx);
                if (e.Number - e.WoundedNumber > 0) return true;
            }
            return false;
        }
    }
}
