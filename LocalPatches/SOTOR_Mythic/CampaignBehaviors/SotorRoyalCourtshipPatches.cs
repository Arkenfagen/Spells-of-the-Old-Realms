using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatch]
    internal static class SotorCourtMarriedRoyalPatch
    {
        private static MethodBase Target() =>
            AccessTools.Method(typeof(RomanceCampaignBehavior), "MarriageCourtshipPossibility", new[] { typeof(Hero), typeof(Hero) });

        private static bool Prepare()
        {
            bool found = Target() != null;
            if (!found) SotorLog.Warn("Royal courtship: RomanceCampaignBehavior.MarriageCourtshipPossibility not found; married royals cannot be courted.");
            return found;
        }

        private static MethodBase TargetMethod() => Target();

        private static readonly MethodInfo Related = AccessTools.Method(typeof(DefaultMarriageModel), "AreHeroesRelated");

        private static readonly System.Collections.Generic.HashSet<string> _told = new System.Collections.Generic.HashSet<string>();

        private static void Why(Hero h, string reason)
        {
            if (reason == null || !SotorRoyalCourtship.IsRoyalBlood(h) || !_told.Add(h.StringId + reason)) return;
            SotorLog.Info($"Royal courtship: {h.Name} ({(h.Spouse != null ? "married" : "unmarried")}, royal blood) cannot be courted: {reason}.");
        }

        private static void Postfix(Hero person1, Hero person2, ref bool __result)
        {
            if (__result) return;
            try
            {
                Hero me = Hero.MainHero;
                Hero other = person1 == me ? person2 : person2 == me ? person1 : null;

                if (other == null || !SotorRoyalCourtship.IsRoyalBlood(other)) return;
                if (!SotorRoyalCourtship.MayCourtRoyal(other)) { Why(other, SotorRoyalCourtship.WhyNot(other)); return; }
                if (FactionManager.IsAtWarAgainstFaction(person1.MapFaction, person2.MapFaction)) { Why(other, "at war"); return; }
                string no = WhyUnsuitable(me, other);
                if (no != null) { Why(other, "native's marriage rules: " + no); return; }
                __result = true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Royal courtship: the married-royal check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static string WhyUnsuitable(Hero me, Hero h)
        {
            var model = Campaign.Current?.Models?.MarriageModel;
            if (model == null) return "no marriage model";
            if (!model.IsClanSuitableForMarriage(me.Clan) || !model.IsClanSuitableForMarriage(h.Clan)) return "a clan that cannot marry (bandit, rebel or gone)";
            if (me.Clan?.Leader == me && h.Clan?.Leader == h) return "both of you lead your clans";
            if (me.IsFemale == h.IsFemale) return "the same sex";
            if (model is DefaultMarriageModel && Related != null && (bool)Related.Invoke(model, new object[] { me, h, 3 })) return "you are related";
            Hero rival = Romance.GetCourtedHeroInOtherClan(me, h);
            if (rival != null && rival != h) return $"you are already courting {rival.Name} of that family (one courtship per family)";
            rival = Romance.GetCourtedHeroInOtherClan(h, me);
            if (rival != null && rival != me) return $"they are courting {rival.Name} of your family";

            if (!me.IsActive || me.Spouse != null || !me.IsLord) return "you are not free to marry";
            if (me.PartyBelongedTo?.MapEvent != null || me.PartyBelongedTo?.Army != null) return "you are in an army or a battle";
            var offers = Campaign.Current.GetCampaignBehavior<TaleWorlds.CampaignSystem.CampaignBehaviors.IMarriageOfferCampaignBehavior>();
            if (offers != null && offers.IsHeroEngaged(me)) return "you are already engaged";

            if (!h.IsLord || h.IsNotable || h.IsTemplate) return "they are not a lord";
            if ((!h.IsActive || h.IsMinorFactionHero) && _told.Add(h.StringId + "flags"))
                SotorLog.Info($"Royal courtship: {h.Name} ({h.StringId}) passes despite native's flags: state={h.HeroState}, " +
                              $"occupation={h.Occupation}, minorFactionHero={h.IsMinorFactionHero}, clan={h.Clan?.Name}, party={h.PartyBelongedTo?.Name}.");
            if (h.PartyBelongedTo?.MapEvent != null || h.PartyBelongedTo?.Army != null) return "they are in an army or a battle";
            int min = h.IsFemale ? model.MinimumMarriageAgeFemale : model.MinimumMarriageAgeMale;
            if (h.CharacterObject.Age < min) return $"too young ({h.CharacterObject.Age:0}, the least is {min})";
            return null;
        }
    }

    [HarmonyPatch]
    internal static class SotorCloseMarriageBarterPatch
    {
        private static readonly string[] Names = { "conversation_finalize_courtship_for_hero_on_condition", "conversation_finalize_courtship_for_other_on_condition" };

        private static bool Prepare()
        {
            foreach (string n in Names)
                if (AccessTools.Method(typeof(RomanceCampaignBehavior), n) == null)
                {
                    SotorLog.Warn($"Royal courtship: RomanceCampaignBehavior.{n} not found; native's marriage barter stays open in the royal stage.");
                    return false;
                }
            return true;
        }

        private static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string n in Names) yield return AccessTools.Method(typeof(RomanceCampaignBehavior), n);
        }

        private static void Postfix(ref bool __result)
        {
            if (!__result || !SotorRoyalCourtship.RoyalStage) return;
            if (SotorRoyalCourtship.MayFinalize(Hero.OneToOneConversationHero)) return;
            __result = false;
        }
    }

    [HarmonyPatch]
    internal static class SotorCourtshipAgreedPatch
    {
        private static MethodBase Target() => AccessTools.Method(typeof(RomanceCampaignBehavior), "conversation_courtship_stage_2_success_on_consequence");

        private static bool Prepare() => Target() != null;

        private static MethodBase TargetMethod() => Target();

        private static void Postfix()
        {
            try
            {
                Hero h = Hero.OneToOneConversationHero;
                if (!SotorRoyalCourtship.Courting || !SotorRoyalCourtship.IsRoyalTarget(h) || h.Spouse != null) return;
                SotorRoyalCourtship.SentToHead(h);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(TaleWorlds.CampaignSystem.Actions.MarriageAction), nameof(TaleWorlds.CampaignSystem.Actions.MarriageAction.Apply))]
    internal static class SotorPromiseNotMarryPatch
    {
        private static bool Prefix(Hero firstHero, Hero secondHero)
        {
            try
            {
                if (!SotorRoyalCourtship.Courting) return true;
                Hero me = Hero.MainHero;
                Hero other = firstHero == me ? secondHero : secondHero == me ? firstHero : null;
                if (other == null || !SotorRoyalCourtship.IsRoyalTarget(other)) return true;
                SotorRoyalCourtship.Promise(other);
                return false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Royal courtship: the promise failed ({ex.GetType().Name}): {ex.Message}; native's marriage goes ahead.");
                return true;
            }
        }
    }

    public static class SotorResetCourtshipCommand
    {
        [TaleWorlds.Library.CommandLineFunctionality.CommandLineArgumentFunction("reset_courtship", "sotor")]
        public static string Run(System.Collections.Generic.List<string> args)
        {
            if (Campaign.Current == null || Hero.MainHero == null) return "Load a campaign first.";
            string q = string.Join(" ", args ?? new System.Collections.Generic.List<string>()).Trim().Trim('"');
            if (q.Length == 0) return "Usage: sotor.reset_courtship <name or id>";
            var found = new System.Collections.Generic.List<Hero>();
            foreach (Hero h in Hero.AllAliveHeroes)
                if (h != Hero.MainHero && (string.Equals(h.StringId, q, StringComparison.OrdinalIgnoreCase)
                                           || string.Equals(h.Name?.ToString(), q, StringComparison.OrdinalIgnoreCase)))
                    found.Add(h);
            if (found.Count == 0) return $"No living hero is called \"{q}\".";
            if (found.Count > 1)
            {
                var ids = new System.Collections.Generic.List<string>();
                foreach (Hero h in found) ids.Add($"{h.Name} ({h.StringId})");
                return "Several match, use the id: " + string.Join(", ", ids);
            }
            Hero who = found[0];
            var was = Romance.GetRomanticLevel(Hero.MainHero, who);
            if (was >= Romance.RomanceLevelEnum.Marriage) return $"{who.Name}: already married to you.";
            TaleWorlds.CampaignSystem.Actions.ChangeRomanticStateAction.Apply(Hero.MainHero, who, Romance.RomanceLevelEnum.Untested);
            SotorLog.Info($"Royal courtship: sotor.reset_courtship {who.Name} ({who.StringId}): {was} -> Untested.");
            return $"{who.Name}: courtship reset ({was} -> Untested). Court them again from the start.";
        }
    }

    [HarmonyPatch]
    internal static class SotorMarriedFlirtPatch
    {
        private static MethodBase Target() => AccessTools.Method(typeof(RomanceCampaignBehavior), "conversation_player_can_open_courtship_on_condition");

        private static bool Prepare() => Target() != null;

        private static MethodBase TargetMethod() => Target();

        private static void Postfix(bool __result)
        {
            try
            {
                Hero h = Hero.OneToOneConversationHero;
                if (!__result || h == null || !Hero.MainHero.IsFemale || !SotorRoyalCourtship.MayCourtMarried(h)) return;
                if (Romance.GetRomanticLevel(Hero.MainHero, h) != Romance.RomanceLevelEnum.Untested) return;
                TaleWorlds.Localization.MBTextManager.SetTextVariable("FLIRTATION_LINE", SotorText.GetObject("sotor_vp2_rc_flirt_married"));
            }
            catch { }
        }
    }
}
