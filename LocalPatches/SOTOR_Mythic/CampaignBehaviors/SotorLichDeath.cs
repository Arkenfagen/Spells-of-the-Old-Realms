using System;
using System.Collections.Generic;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorLichDeath
    {
        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        public static bool Pending => B != null && B.Get(SotorMythicPathBehavior.KLichDied) > 0;

        public static bool ForceNext;

        private enum Step { None, Scene, Entering }

        private static Step _step;
        private static bool _lost;
        private static CultureObject _killerCulture;

        public static void OnMainAgentDown(Agent agent, Agent affector, KillingBlow blow)
        {
            try
            {

                if (AbilitySystem.Missions.SotorGravemootSiegeTest.InGravemoot(Mission.Current)) return;
                Hero main = Hero.MainHero;
                var character = agent?.Character as CharacterObject;
                if (main == null || Campaign.Current == null || B == null || Pending || character == null || character.HeroObject != main) return;
                if (!SotorMythicPathBehavior.IsLich(main)) return;
                PartyBase own = agent.GetComponent<SandBox.CampaignAgentComponent>()?.OwnerParty ?? PartyBase.MainParty;
                PartyBase enemy = affector?.GetComponent<SandBox.CampaignAgentComponent>()?.OwnerParty;
                bool canKillBlunt = blow.WeaponRecordWeaponFlags.HasAnyFlag(WeaponFlags.CanKillEvenIfBlunt);
                float survival = Campaign.Current.Models.PartyHealingModel.GetSurvivalChance(own, character, blow.DamageType, canKillBlunt, enemy);
                float roll = MBRandom.RandomFloat;
                bool dead = ForceNext || roll < 1f - survival;
                ForceNext = false;
                SotorLog.Info($"Lich death: the lich falls (death chance {(1f - survival) * 100f:0.0}%, rolled {roll * 100f:0.0}): "
                              + (dead ? "DEAD, his phylactery takes him." : "only knocked out."));
                if (!dead) return;
                B.SetFlag(SotorMythicPathBehavior.KLichDied, true);
                B.Add(SotorMythicPathBehavior.KLichDeaths, 1);
                _killerCulture = (affector?.Character as CharacterObject)?.Culture;
                _lost = false;
                _step = Step.None;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich death: the roll failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void ForceDeath(string why, CultureObject killers = null)
        {
            try
            {
                Hero main = Hero.MainHero;
                if (B == null || main == null || !SotorMythicPathBehavior.IsLich(main)) return;
                if (!Pending)
                {
                    B.SetFlag(SotorMythicPathBehavior.KLichDied, true);
                    B.Add(SotorMythicPathBehavior.KLichDeaths, 1);
                    _killerCulture = killers ?? MBObjectManager.Instance.GetObject<CultureObject>("sotor_skeleton");
                    _step = Step.None;
                }
                _lost = true;
                SotorLog.Info($"Lich death: DEAD, {why}; his phylactery takes him.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich death: the forced death failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void NotTaken()
        {
            _lost = true;
            SotorLog.Info("Lich death: the battle is lost, but there is no body to take; he is not made a prisoner.");
        }

        public static void OnGameMenuOpened(MenuCallbackArgs args)
        {
            try
            {
                if (!Pending) return;
                string id = args?.MenuContext?.GameMenu?.StringId;
                if ((id == "defeated_and_taken_prisoner" || id == "taken_prisoner") && Hero.MainHero != null && !Hero.MainHero.IsPrisoner)
                {
                    SotorNextFrame.Run(() =>
                    {
                        try { GameMenu.ExitToLast(); }
                        catch (Exception ex) { SotorLog.Warn($"Lich death: leaving the capture menu failed ({ex.GetType().Name}): {ex.Message}"); }
                    });
                    return;
                }

                if (_step == Step.Entering && id == "hideout_place" && Settlement.CurrentSettlement != null
                    && Settlement.CurrentSettlement == Sanctum())
                {
                    Finish("he wakes in the pool of his Hidden Sanctum");
                    SotorNextFrame.Run(() =>
                    {
                        AbilitySystem.Missions.SotorMythicBaseMission.WakeInPool = true;
                        AbilitySystem.Missions.SotorMythicBaseMission.Open(AbilitySystem.Missions.SotorMythicBaseMission.Sanctum);
                    });
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich death: the menu step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void OnTick(float dt)
        {
            if (!Pending)
            {
                _step = Step.None;
                return;
            }
            if (_step != Step.None) return;
            try
            {
                Hero main = Hero.MainHero;
                if (main == null || Mission.Current != null) return;

                if (main.IsPrisoner)
                {
                    Finish("he was taken prisoner after all; he stays one");
                    return;
                }
                if (MobileParty.MainParty?.MapEvent != null || PlayerEncounter.Current != null || Campaign.Current.CurrentMenuContext != null) return;
                if (Campaign.Current.ConversationManager?.IsConversationInProgress == true) return;
                _step = Step.Scene;
                ShowScene();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich death: the step after the battle failed ({ex.GetType().Name}): {ex.Message}");
                Finish("an error");
            }
        }

        private static void ShowScene()
        {
            Hero main = Hero.MainHero;
            SceneNotificationData native;
            if (_lost) native = new MainHeroBattleDeathNotificationItem(main, _killerCulture);
            else native = new MainHeroBattleVictoryDeathNotificationItem(main, Allies());
            SotorLog.Info($"Lich death: native's {(_lost ? "defeat" : "victory")} death scene.");
            MBInformationManager.ShowSceneNotification(new SotorLichDeathScene(native, () => SotorNextFrame.Run(GoHome)));
        }

        private static List<CharacterObject> Allies()
        {
            var heroes = new List<CharacterObject>();
            var troops = new List<CharacterObject>();
            var roster = MobileParty.MainParty?.MemberRoster;
            if (roster != null)
            {
                for (int i = 0; i < roster.Count; i++)
                {
                    CharacterObject c = roster.GetCharacterAtIndex(i);
                    if (c == null || c == CharacterObject.PlayerCharacter) continue;
                    (c.IsHero ? heroes : troops).Add(c);
                }
            }
            heroes.AddRange(troops);
            return heroes.Count > 3 ? heroes.GetRange(0, 3) : heroes;
        }

        private static void GoHome()
        {
            try
            {
                Settlement sanctum = Sanctum();
                MobileParty party = MobileParty.MainParty;
                if (sanctum == null || party == null)
                {
                    Finish("no Hidden Sanctum to wake in; he gets up where he fell");
                    return;
                }
                party.Position = sanctum.GatePosition;
                party.IsCurrentlyAtSea = false;
                _step = Step.Entering;
                SotorLog.Info($"Lich death: the phylactery pulls him back to {sanctum.Name}.");
                EncounterManager.StartSettlementEncounter(party, sanctum);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich death: the way home failed ({ex.GetType().Name}): {ex.Message}");
                Finish("an error");
            }
        }

        private static Settlement Sanctum()
        {
            string id = B?.SanctumId;
            return string.IsNullOrEmpty(id) ? null : Settlement.Find(id);
        }

        private static void Finish(string why)
        {
            B?.SetFlag(SotorMythicPathBehavior.KLichDied, false);
            _step = Step.None;
            _lost = false;
            SotorLog.Info($"Lich death: done ({why}).");
        }
    }

    [HarmonyPatch(typeof(TakePrisonerAction), nameof(TakePrisonerAction.Apply))]
    public static class SotorLichNotTakenPatch
    {
        public static bool Prefix(Hero prisonerCharacter)
        {
            try
            {
                if (prisonerCharacter == null || prisonerCharacter != Hero.MainHero || !SotorLichDeath.Pending) return true;
                SotorLichDeath.NotTaken();
                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
