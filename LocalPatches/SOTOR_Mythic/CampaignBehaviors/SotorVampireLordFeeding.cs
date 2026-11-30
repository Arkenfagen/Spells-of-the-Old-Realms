using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;

namespace SOTOR.CampaignBehaviors
{

    public sealed class SotorVampireLordFeeding : CampaignBehaviorBase
    {
        private static bool _warned;

        public override void RegisterEvents()
        {
            CampaignEvents.MapEventEnded.AddNonSerializedListener(this, OnMapEventEnded);
            CampaignEvents.DailyTickPartyEvent.AddNonSerializedListener(this, OnDailyTickParty);
        }

        public override void SyncData(IDataStore dataStore)
        {
        }

        public static bool IsVampireLord(Hero hero)
        {
            if (hero == null || hero == Hero.MainHero || !hero.IsAlive) return false;
            var kind = SotorMythicGifts.KindOf(hero);
            return kind == SotorMythicGifts.UndeadKind.AncientVampire || kind == SotorMythicGifts.UndeadKind.Vampire;
        }

        private void OnMapEventEnded(MapEvent mapEvent)
        {
            try
            {
                if (mapEvent == null) return;
                foreach (PartyBase p in mapEvent.InvolvedParties)
                {
                    if (p != null && p.IsMobile) Feed(p.MobileParty, "after the battle");
                }
            }
            catch (Exception ex)
            {
                WarnOnce(ex);
            }
        }

        private void OnDailyTickParty(MobileParty party)
        {
            try
            {
                if (party != null && party.MapEvent == null) Feed(party, "daily");
            }
            catch (Exception ex)
            {
                WarnOnce(ex);
            }
        }

        private static void Feed(MobileParty party, string when)
        {
            if (party == null || party.IsMainParty || !party.IsActive || party.PrisonRoster == null || party.PrisonRoster.TotalRegulars <= 0) return;
            Hero lord = party.LeaderHero;
            if (!IsVampireLord(lord)) return;
            int risen = SotorDarkRite.FeedParty(party);
            if (risen > 0) SotorLog.Info($"Vampire lord feeding: {lord.Name} fed on prisoners ({when}), {risen} vampire(s) rose in {party.Name}.");
        }

        private static void WarnOnce(Exception ex)
        {
            if (_warned) return;
            _warned = true;
            SotorLog.Warn($"Vampire lord feeding failed ({ex.GetType().Name}): {ex.Message}. Their prisoners are sold as native does.");
        }
    }
}
