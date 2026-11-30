using System;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;

namespace SOTOR.CampaignBehaviors
{

    public class SotorNoPrisonersBehavior : CampaignBehaviorBase
    {
        private bool _mainHeroDies;
        private bool _diesFree;
        private Hero _killer;
        private bool _inBarrowFight;

        public override void RegisterEvents()
        {
            CampaignEvents.HeroPrisonerTaken.AddNonSerializedListener(this, OnHeroPrisonerTaken);
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, OnGameMenuOpened);
            CampaignEvents.OnMissionStartedEvent.AddNonSerializedListener(this, OnMissionStarted);
            CampaignEvents.MapEventEnded.AddNonSerializedListener(this, OnMapEventEnded);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorDeadTakeNoPrisoners", ref _mainHeroDies);
            dataStore.SyncData("_sotorDeadTakeNoPrisonersKiller", ref _killer);
            dataStore.SyncData("_sotorDeadTakeNoPrisonersFree", ref _diesFree);
        }

        private void OnMissionStarted(TaleWorlds.Core.IMission mission)
        {
            try
            {
                var s = TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.EncounterSettlement
                        ?? TaleWorlds.CampaignSystem.Settlements.Settlement.CurrentSettlement;
                _inBarrowFight = s != null && SotorRestlessCryptBehavior.IsCrypt(s);
            }
            catch
            {
                _inBarrowFight = false;
            }
        }

        private void OnMapEventEnded(TaleWorlds.CampaignSystem.MapEvents.MapEvent mapEvent)
        {
            try
            {
                if (!_inBarrowFight || mapEvent == null || !mapEvent.IsPlayerMapEvent) return;
                _inBarrowFight = false;
                var s = mapEvent.MapEventSettlement;
                if (s == null || !SotorRestlessCryptBehavior.IsCrypt(s)) return;
                bool lost = mapEvent.HasWinner && mapEvent.WinningSide != mapEvent.PlayerSide;
                if (!lost || !SotorSettings.RestlessDeadKillPlayer) return;
                _mainHeroDies = true;
                _diesFree = true;
                _killer = null;
                SotorLog.Info($"No prisoners: {Hero.MainHero?.Name} lost the fight for the barrow {s.StringId} - the dead take no prisoners; he will die.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"No prisoners: the barrow fight's end could not be read ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnHeroPrisonerTaken(PartyBase captor, Hero prisoner)
        {
            try
            {
                if (prisoner == null || prisoner != Hero.MainHero || captor == null) return;
                if (!TakesNoPrisoners(captor, out string why)) return;
                _mainHeroDies = true;
                _killer = captor.LeaderHero;
                SotorLog.Info($"No prisoners: {Hero.MainHero.Name} was taken by {captor.Name} ({why}) - he will die instead.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"No prisoners: capture check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnGameMenuOpened(MenuCallbackArgs args)
        {
            if (!_mainHeroDies) return;
            _mainHeroDies = false;
            bool free = _diesFree;
            _diesFree = false;
            Hero killer = _killer;
            _killer = null;
            try
            {
                Hero me = Hero.MainHero;
                if (me == null || !me.IsAlive || (!me.IsPrisoner && !free)) return;
                KillCharacterAction.ApplyByBattle(me, killer);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"No prisoners: the kill failed ({ex.GetType().Name}): {ex.Message} - the player stays a prisoner.");
            }
        }

        private static bool TakesNoPrisoners(PartyBase captor, out string why)
        {
            why = null;
            MobileParty band = captor.MobileParty;
            if (SotorSettings.RestlessDeadKillPlayer && band != null
                && (SotorRestlessDeadBehavior.IsRestlessDead(band) || SotorRestlessDeadBehavior.HasRogueNecromancer(band)))
            {
                why = "the Restless Dead";
                return true;
            }
            Hero leader = captor.LeaderHero;
            if (SotorSettings.NecromancerLordsKillPlayer && leader != null
                && leader.GetExtendedInfo()?.HasLore(SotorLores.LoreOfNecromancy) == true)
            {
                why = "a necromancer lord";
                return true;
            }
            return false;
        }
    }
}
