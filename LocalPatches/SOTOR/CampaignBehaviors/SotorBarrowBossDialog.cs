using System;
using SandBox.Missions.MissionLogics.Hideout;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.CampaignBehaviors
{

    internal static class SotorBarrowBossDialog
    {
        private const int Priority = 200;

        internal static void AddDialogs(CampaignGameStarter starter)
        {
            starter.AddDialogLine("sotor_barrow_boss_necromancer", "start", "sotor_barrow_boss_choice",
                SotorText.Get("sotor_barrow_boss_necromancer"), InBarrowBossTalk, null, Priority);
            starter.AddPlayerLine("sotor_barrow_boss_duel", "sotor_barrow_boss_choice", "close_window",
                SotorText.Get("sotor_barrow_boss_duel"), null, StartDuel, 100);
            starter.AddPlayerLine("sotor_barrow_boss_battle", "sotor_barrow_boss_choice", "close_window",
                SotorText.Get("sotor_barrow_boss_battle"), null, StartBattle, 100, HasMen);
        }

        private static bool InBarrowBossTalk()
        {
            try
            {
                Settlement s = PlayerEncounter.EncounteredParty?.Settlement;
                if (s == null || !s.IsHideout) return false;
                if (!SotorRestlessCryptBehavior.IsCrypt(s) && !SotorRogueNecromancer.Is(CharacterObject.OneToOneConversationCharacter)) return false;
                Mission m = Mission.Current;
                return m != null && (m.GetMissionBehavior<HideoutMissionController>() != null
                                     || m.GetMissionBehavior<HideoutAmbushMissionController>() != null);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: boss talk check failed ({ex.GetType().Name}): {ex.Message}; native's line stands.");
                return false;
            }
        }

        internal static void NameTheBoss(Mission mission)
        {
            try
            {
                HideoutAmbushMissionController ambush = mission?.GetMissionBehavior<HideoutAmbushMissionController>();
                if (ambush == null) return;
                Settlement s = Settlement.CurrentSettlement;
                if (s == null || !SotorRestlessCryptBehavior.IsCrypt(s)) return;

                CharacterObject quest = SotorRestlessCryptBehavior.QuestBoss(s);
                if (quest != null)
                {
                    ambush.SetOverriddenHideoutBossCharacterObject(quest);
                    SotorLog.Info($"Barrows: sneaking into the barrow {s.StringId}; its boss is {quest.StringId}.");
                    return;
                }
                if (!SotorRestlessCryptBehavior.HasHealthyNecromancerInside(s)) return;
                ambush.SetOverriddenHideoutBossCharacterObject(SotorRogueNecromancer.Troop);
                SotorLog.Info($"Barrows: sneaking into the barrow {s.StringId}; the Necromancer is the boss.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: could not name the boss ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void StartDuel()
        {
            Mission m = Mission.Current;
            if (m?.GetMissionBehavior<HideoutMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutMissionController.StartBossFightDuelMode;
            else if (m?.GetMissionBehavior<HideoutAmbushMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutAmbushMissionController.StartBossFightDuelMode;
        }

        private static void StartBattle()
        {
            Mission m = Mission.Current;
            if (m?.GetMissionBehavior<HideoutMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutMissionController.StartBossFightBattleMode;
            else if (m?.GetMissionBehavior<HideoutAmbushMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutAmbushMissionController.StartBossFightBattleMode;
        }

        private static bool HasMen(out TextObject explanation)
        {
            explanation = TextObject.GetEmpty();
            foreach (Agent a in Mission.Current.PlayerTeam.ActiveAgents)
            {
                if (!a.IsMount && a.Character != CharacterObject.PlayerCharacter) return true;
            }
            explanation = SotorText.GetObject("sotor_barrow_boss_no_men");
            return false;
        }
    }
}
