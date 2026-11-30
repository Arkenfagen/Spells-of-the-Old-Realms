using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace SOTOR.AbilitySystem
{

    public static class SotorSkeletonGuardLines
    {

        private static readonly Dictionary<string, string[]> SentenceLines = new Dictionary<string, string[]>
        {
            { "castle_guard_start", new[] { "sotor_skel_gate_speak" } },
            { "castle_guard_start_criminal", new[] { "sotor_skel_gate_guilty_1" } },
            { "castle_guard_ask_criminal", new[] { "sotor_skel_gate_speak" } },
            { "castle_guard_no_permission_nobody_inside", new[] { "sotor_skel_gate_empty" } },
            { "castle_guard_player_can_enter", new[] { "sotor_skel_gate_pass" } },
            { "castle_guard_no_permission", new[] { "sotor_skel_gate_nameless" } },
            { "castle_guard_let_player_in", new[] { "sotor_skel_gate_gold" } },

            { "common_encounter_ultimatum_war", new[] { "sotor_skel_band_no_surrender" } },
            { "common_encounter_ultimatum_surrender", new[] { "sotor_skel_band_surrender" } },
            { "common_encounter_declined_looters_to_join_war_surrender", new[] { "sotor_skel_band_surrender" } },
            { "common_encounter_ultimatum_war_2", new[] { "sotor_skel_band_refused" } },
            { "bandit_attacker_try_leave_success", new[] { "sotor_skel_band_leave_ok" } },
            { "bandit_attacker_try_leave_fail", new[] { "sotor_skel_band_leave_no" } },

            { "fb_lads_talk", new[] { "sotor_skel_lads_serve" } },
        };

        private static readonly Dictionary<string, string[]> NecromancerLines = new Dictionary<string, string[]>
        {
            { "common_encounter_ultimatum_war", new[] { "sotor_rogue_necro_no_surrender" } },
            { "common_encounter_ultimatum_surrender", new[] { "sotor_rogue_necro_surrender" } },
            { "common_encounter_declined_looters_to_join_war_surrender", new[] { "sotor_rogue_necro_surrender" } },
            { "common_encounter_ultimatum_war_2", new[] { "sotor_rogue_necro_refused" } },
            { "bandit_attacker_try_leave_success", new[] { "sotor_rogue_necro_leave_ok" } },
            { "bandit_attacker_try_leave_fail", new[] { "sotor_rogue_necro_leave_no" } },
        };

        private static AccessTools.FieldRef<ConversationManager, int> _currentSentence;
        private static AccessTools.FieldRef<ConversationManager, List<ConversationSentence>> _sentences;
        private static AccessTools.FieldRef<ConversationManager, TextObject> _currentSentenceText;

        private const string TypeName = "SandBox.CampaignBehaviors.GuardsCampaignBehavior";
        private const string MethodName = "conversation_guard_start_on_condition";

        private static readonly string[] Duty =
            { "sotor_skel_guard_duty_1", "sotor_skel_guard_duty_2", "sotor_skel_guard_duty_3", "sotor_skel_guard_duty_4" };
        private static readonly string[] Flash =
        {
            "sotor_skel_guard_flash_1", "sotor_skel_guard_flash_2", "sotor_skel_guard_flash_3",
            "sotor_skel_guard_flash_4", "sotor_skel_guard_flash_5", "sotor_skel_guard_flash_6",
        };
        private static readonly string[] Owner = { "sotor_skel_guard_owner_1", "sotor_skel_guard_owner_2" };
        private static readonly string[] Lawless = { "sotor_skel_guard_lowsec_1" };
        private static readonly string[] Safe = { "sotor_skel_guard_highsec_1" };

        private const float FlashChance = 0.3f;
        private const float SituationChance = 0.5f;

        private static bool _tried;

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            if (SubModule.HarmonyInstance == null) return;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                Type type = AccessTools.TypeByName(TypeName);
                MethodInfo target = type != null ? AccessTools.Method(type, MethodName) : null;
                if (target == null)
                {
                    SotorLog.Warn($"Skeleton guard lines: {TypeName}.{MethodName} not found - skeleton guards keep the native lines.");
                }
                else
                {
                    harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorSkeletonGuardLines)
                        .GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic)));
                    SotorLog.Info("Skeleton guard lines: skeleton town and castle guards speak like the dead.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Skeleton guard lines: hook failed ({ex.GetType().Name}): {ex.Message}.");
            }

            try
            {
                var harmony = SubModule.HarmonyInstance;
                MethodInfo update = AccessTools.Method(typeof(ConversationManager), "UpdateCurrentSentenceText");
                _currentSentence = AccessTools.FieldRefAccess<ConversationManager, int>("_currentSentence");
                _sentences = AccessTools.FieldRefAccess<ConversationManager, List<ConversationSentence>>("_sentences");
                _currentSentenceText = AccessTools.FieldRefAccess<ConversationManager, TextObject>("_currentSentenceText");
                if (update == null)
                {
                    SotorLog.Warn("Skeleton guard lines: ConversationManager.UpdateCurrentSentenceText not found - skeleton gate guards keep the native lines.");
                    return;
                }
                harmony.Patch(update, postfix: new HarmonyMethod(typeof(SotorSkeletonGuardLines)
                    .GetMethod(nameof(SentencePostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info("Skeleton guard lines: skeleton castle gate guards speak like the dead.");
            }
            catch (Exception ex)
            {
                _currentSentence = null;
                SotorLog.Warn($"Skeleton guard lines: gate hook failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        private static void SentencePostfix(ConversationManager __instance)
        {
            try
            {
                if (_currentSentence == null || __instance == null) return;
                int index = _currentSentence(__instance);
                var sentences = _sentences(__instance);
                if (index < 0 || sentences == null || index >= sentences.Count) return;
                string id = sentences[index]?.Id;
                if (id == null) return;
                string[] pool;
                var speaker = CharacterObject.OneToOneConversationCharacter;
                if (SentenceLines.TryGetValue(id, out pool))
                {
                    if (!SkeletonUpkeep.IsSkeletonChar(speaker))
                    {
                        if (!SotorRogueNecromancer.Is(speaker) || !NecromancerLines.TryGetValue(id, out pool)) return;
                    }
                }
                else return;

                int pick = pool.Length == 1 ? 0 : (int)(CampaignTime.Now.ToHours % pool.Length);
                _currentSentenceText(__instance) = SotorText.GetObject(pool[pick]);
            }
            catch
            {

            }
        }

        private static void Postfix(ref bool __result)
        {
            if (!__result) return;
            try
            {
                if (!SkeletonUpkeep.IsSkeletonChar(CharacterObject.OneToOneConversationCharacter)) return;
                MBTextManager.SetTextVariable("GUARD_COMMENT", PickLine(), false);
            }
            catch
            {

            }
        }

        private static TextObject PickLine()
        {
            string[] situation = null;
            var settlement = Settlement.CurrentSettlement;
            if (settlement != null && Hero.MainHero != null)
            {
                if (settlement.OwnerClan == Hero.MainHero.Clan || settlement.MapFaction?.Leader == Hero.MainHero)
                    situation = Owner;
                else if (settlement.IsTown && settlement.Town != null && settlement.Town.Security <= 40f)
                    situation = Lawless;
                else if (settlement.IsTown && settlement.Town != null && settlement.Town.Security >= 70f)
                    situation = Safe;
            }

            string[] pool = situation != null && MBRandom.RandomFloat < SituationChance
                ? situation
                : (MBRandom.RandomFloat < FlashChance ? Flash : Duty);
            return SotorText.GetObject(pool[MBRandom.RandomInt(pool.Length)]);
        }
    }
}
