using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using K = SOTOR.AbilitySystem.Missions.SotorBloodKeepMission;
using H = SOTOR.AbilitySystem.Missions.SotorVampireHouse;
using M = SOTOR.AbilitySystem.Missions.SotorTownMassacre;
using R = SOTOR.AbilitySystem.Missions.SotorCountessReturns;
using W = SOTOR.AbilitySystem.Missions.SotorRedWedding;
using N = SOTOR.AbilitySystem.Missions.SotorCountessNight;

namespace SOTOR.CampaignBehaviors
{

    internal static class SotorTalkListeners
    {
        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static Agent InTalk(Agent a)
        {
            if (a == null || !a.IsActive()) return null;
            var agents = Campaign.Current?.ConversationManager?.ConversationAgents;
            return agents != null && agents.Any(c => (object)c == a) ? a : null;
        }

        private static Agent Elder() => InTalk(K.ElderAgent) ?? InTalk(H.ElderAgent) ?? InTalk(M.ElderAgent) ?? InTalk(R.ElderAgent)
                                        ?? InTalk(W.ElderAgent) ?? InTalk(N.ElderAgent);
        private static Agent Countess() => InTalk(K.CountessAgent) ?? InTalk(H.CountessAgent) ?? InTalk(R.CountessAgent)
                                           ?? InTalk(W.CountessAgent) ?? InTalk(N.CountessAgent);
        private static Agent Rowan() => InTalk(K.RowanAgent) ?? InTalk(H.RowanAgent) ?? InTalk(M.RowanAgent) ?? InTalk(W.RowanAgent)
                                        ?? InTalk(N.RowanAgent);
        private static Agent Halder() => InTalk(K.HalderAgent) ?? InTalk(R.HalderAgent) ?? InTalk(N.HalderAgent);

        private static Agent Lord() => InTalk(H.AnyLord);
        private static Agent Witness() => InTalk(K.AnyWitness);
        private static Agent Bride() => InTalk(W.BrideAgent);
        private static Agent Priest() => InTalk(W.PriestAgent);

        private static readonly Dictionary<string, Func<Agent>> To = new Dictionary<string, Func<Agent>>
        {

            ["s3_the_house_8"] = Elder,
            ["s3_the_house_9"] = Rowan,

            ["s5_arrival_1"] = Lord,
            ["s5_arrival_2"] = Elder,
            ["s5_arrival_3"] = Lord,
            ["s5_arrival_4"] = Elder,
            ["s5_arrival_5"] = Countess,
            ["s5_arrival_12"] = Countess,
            ["s5_the_toast_1"] = Lord,
            ["s5_the_toast_2"] = Lord,
            ["s5_the_toast_3"] = Elder,

            ["s6_dragon_blood_done_2"] = Elder,
            ["s6_dragon_blood_done_3"] = Countess,
            ["s6_dragon_blood_done_4"] = Elder,
            ["s6_dragon_blood_done_5"] = Countess,
            ["s6_dragon_blood_done_6"] = Elder,

            ["s7_the_report_1"] = Rowan,
            ["s7_the_report_2"] = Elder,
            ["s7_the_report_3"] = Rowan,
            ["s7_the_report_4"] = Elder,
            ["s7_the_report_12"] = Elder,
            ["s7_the_report_13"] = Countess,
            ["s7_the_report_14"] = Elder,
            ["s7_the_report_15"] = Countess,
            ["s7_the_report_16"] = Elder,
            ["s7_the_report_17"] = Countess,

            ["s8_the_reconvening_2"] = Elder,
            ["s8_the_reconvening_3"] = Elder,
            ["s8_the_reconvening_4"] = Countess,
            ["s8_the_reconvening_5"] = Elder,
            ["s8_the_reconvening_6"] = Elder,
            ["s8_the_reconvening_8"] = Elder,
            ["s8_the_reconvening_12"] = Countess,
            ["s8_the_reconvening_13"] = Countess,
            ["s8_the_reconvening_14"] = Elder,
            ["s8_the_reconvening_15"] = Countess,

            ["s8_the_grand_lector_8"] = Halder,
            ["s8_the_grand_lector_6"] = Countess,
            ["s8_the_grand_lector_9"] = Countess,
            ["s8_the_grand_lector_10"] = Elder,

            ["s8_the_keep_is_ours_4"] = Elder,
            ["s8_the_keep_is_ours_5"] = Countess,
            ["s8_the_keep_is_ours_6"] = Elder,
            ["s8_the_keep_is_ours_9"] = Countess,
            ["s8_the_keep_is_ours_10"] = Elder,
            ["s8_the_keep_is_ours_11"] = Countess,

            ["s8_the_knighting_4"] = Witness,
            ["s8_the_knighting_5"] = Elder,
            ["s8_the_knighting_18"] = Elder,
            ["s8_the_knighting_19"] = Witness,

            ["s10_reckoning_3"] = Elder,
            ["s10_reckoning_4"] = Countess,
            ["s10_reckoning_5"] = Elder,
            ["s10_reckoning_6"] = Elder,
            ["s10_reckoning_7"] = Countess,
            ["s10_reckoning_8"] = Elder,
            ["s10_reckoning_9"] = Elder,
            ["s10_reckoning_10"] = Countess,
            ["s10_reckoning_11"] = Elder,
            ["s10_reckoning_13"] = Countess,
            ["s10_reckoning_14"] = Elder,
            ["s10_reckoning_15"] = Countess,
            ["s10_kings_answer_1"] = Countess,
            ["s10_kings_answer_3"] = Elder,
            ["s10_kings_answer_6"] = Countess,
            ["sotor_vp2_ka_enough_r"] = Countess,
            ["s11_the_countess_returns_5"] = Elder,
            ["s10_against_countess_1"] = Countess,

            ["sotor_vp2_rw_wed_priest_halder"] = Elder,
            ["sotor_vp2_rw_wed_priest"] = Elder,
            ["sotor_vp2_rw_wed_mockery"] = Countess,
            ["sotor_vp2_rw_wed_thanks"] = Halder,

            ["s11_the_elders_way_10"] = Elder,
            ["s11_the_elders_way_11"] = Rowan,

            ["s11_the_countess_returns_2"] = Halder,
            ["s11_the_countess_returns_3"] = Countess,
            ["s11_the_countess_returns_7"] = Countess,

            ["s10_the_wedding_4"] = Bride,
            ["s10_the_wedding_5"] = Priest,
            ["s10_the_wedding_8"] = Countess,
            ["s10_after_the_hall_2"] = Countess,
            ["s10_after_the_hall_3"] = Countess,
            ["s10_after_the_hall_4"] = Countess,
            ["s10_after_the_hall_5"] = Elder,
            ["s10_after_the_hall_6"] = Countess,
            ["s10_after_the_hall_7"] = Elder,
            ["s10_after_the_hall_8"] = Countess,
            ["s11_the_falling_out_4"] = Countess,
            ["s11_the_countesss_way_2"] = Elder,
            ["s11_the_countesss_way_3"] = Rowan,

            ["s11_the_throne_room_5"] = Elder,
            ["s11_the_throne_room_9"] = Elder,
            ["s11_the_puppet_1"] = Elder,
            ["s11_the_puppet_2"] = Countess,
            ["s11_her_offer_5"] = Halder,
        };

        internal static int Count => To.Count;

        internal static Func<Agent> For(string textId) => textId != null && To.TryGetValue(textId, out var f) ? f : null;

        internal static bool IsListener(IAgent a, Func<Agent> to, Func<Agent> speaker)
        {
            Agent listener = to?.Invoke();
            if (listener != null && !ReferenceEquals(listener, speaker?.Invoke())) return (object)a == listener;
            return IsPlayer(a);
        }
    }
}
