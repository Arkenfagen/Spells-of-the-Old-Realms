using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Localization;

namespace SOTOR.AbilitySystem
{

    public static class SotorSkeletonDeserters
    {
        private const string TypeName = "TaleWorlds.CampaignSystem.CampaignBehaviors.BanditInteractionsCampaignBehavior";
        private static bool _tried;

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Type type = AccessTools.TypeByName(TypeName);
            if (type == null)
            {
                SotorLog.Warn("Skeleton deserters: BanditInteractionsCampaignBehavior not found - native bandit lines and recruiting.");
                return;
            }
            Hook(harmony, type, "bandit_neutral_greet_on_condition", nameof(GreetPostfix));
            Hook(harmony, type, "bandit_start_defender_condition", nameof(RobberyPostfix));
            Hook(harmony, typeof(ConversationHelper), nameof(ConversationHelper.GetConversationCharacterPartyLeader), nameof(LeaderPostfix));
        }

        private static void LeaderPostfix(PartyBase party, ref CharacterObject __result)
        {
            try
            {
                if (party == null || party.LeaderHero != null || __result == null) return;
                if (SotorRogueNecromancer.Is(__result)) return;
                var mobile = party.MobileParty;
                if (SOTOR.CampaignBehaviors.SotorRestlessDeadBehavior.HasRogueNecromancer(mobile))
                {
                    __result = SotorRogueNecromancer.Troop;
                    return;
                }
                if (!SOTOR.CampaignBehaviors.SotorRestlessDeadBehavior.IsRestlessDead(mobile)) return;
                CharacterObject best = null;
                foreach (TroopRosterElement e in party.MemberRoster.GetTroopRoster())
                {
                    if (e.Number > 0 && SkeletonUpkeep.IsSkeletonChar(e.Character) && (best == null || e.Character.Tier > best.Tier))
                        best = e.Character;
                }
                if (best != null) __result = best;
            }
            catch { }
        }

        private static void Hook(Harmony harmony, Type type, string method, string postfix)
        {
            try
            {
                MethodInfo target = AccessTools.Method(type, method);
                if (target == null)
                {
                    SotorLog.Warn($"Skeleton deserters: {method} not found - native behaviour there.");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorSkeletonDeserters)
                    .GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info($"Skeleton deserters: hooked {method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Skeleton deserters: {method} hook failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        private static string LinePrefix
        {
            get
            {
                var speaker = CharacterObject.OneToOneConversationCharacter;
                if (SkeletonUpkeep.IsSkeletonChar(speaker)) return "sotor_skel_band";
                if (SotorRogueNecromancer.Is(speaker)) return "sotor_rogue_necro";
                return null;
            }
        }

        private static void GreetPostfix(ref bool __result)
        {
            if (!__result) return;
            try
            {
                string p = LinePrefix;
                if (p == null) return;
                MBTextManager.SetTextVariable("BANDIT_NEUTRAL_GREETING", SotorText.GetObject(p + "_greet"), false);
            }
            catch { }
        }

        private static void RobberyPostfix(ref bool __result)
        {
            if (!__result) return;
            try
            {
                string p = LinePrefix;
                if (p == null) return;
                MBTextManager.SetTextVariable("ROBBERY_THREAT", SotorText.GetObject(p + "_threat"), false);
                MBTextManager.SetTextVariable("ROBBERY_PAY_AGREEMENT", SotorText.GetObject(p + "_pay"), false);
                MBTextManager.SetTextVariable("ROBBERY_CONCLUSION", SotorText.GetObject(p + "_paid"), false);
                MBTextManager.SetTextVariable("ROBBERY_START_FIGHT", SotorText.GetObject(p + "_fight"), false);
            }
            catch { }
        }
    }
}
