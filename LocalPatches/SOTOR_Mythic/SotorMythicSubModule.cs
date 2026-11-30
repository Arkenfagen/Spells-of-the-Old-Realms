using System;
using Bannerlord.UIExtenderEx;
using HarmonyLib;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.Mythic
{

    public class SotorMythicSubModule : MBSubModuleBase
    {
        private UIExtender _uiExtender;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            SotorLog.Info("Mythic Quests module load.");
            SotorPatchCategories.Register(typeof(SotorMythicSubModule).Assembly);
            try
            {
                Harmony harmony = SubModule.HarmonyInstance ?? new Harmony("sotor.mythic.harmony");
                harmony.PatchAllUncategorized(typeof(SotorMythicSubModule).Assembly);
                SotorLog.Info("Mythic Quests: Harmony uncategorized patches applied.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Mythic Quests: Harmony PatchAll failed: {ex.GetType().Name}: {ex.Message}");
            }
            try
            {
                _uiExtender = UIExtender.Create("SOTOR_Mythic");
                _uiExtender.Register(typeof(SotorMythicSubModule).Assembly);
                _uiExtender.Enable();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic Quests: UIExtenderEx failed ({ex.GetType().Name}): {ex.Message}");
            }
            FillHooks();
        }

        private bool _lateDone;

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (_lateDone) return;
            _lateDone = true;

            try { SotorSanctumTooltip.Install(); }
            catch (Exception ex) { SotorLog.Warn($"Mythic Quests: the Sanctum tooltip failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        protected override void InitializeGameStarter(Game game, IGameStarter starterObject)
        {

            SotorBloodKnightUpgrade.RegisterCategory(game);
            if (game.GameType is Campaign && starterObject is CampaignGameStarter campaignStarter)
            {

                campaignStarter.AddBehavior(new SotorUndeadLordsBehavior());

                campaignStarter.AddBehavior(new SotorMythicPathBehavior());
                campaignStarter.AddBehavior(new SotorMythicMenusBehavior());
                campaignStarter.AddBehavior(new SotorBloodKissBehavior());
                campaignStarter.AddBehavior(new SotorHunterHideout());
                campaignStarter.AddBehavior(new SotorBloodKeepBehavior());
                campaignStarter.AddBehavior(new SotorRowanGuard());
                campaignStarter.AddBehavior(new SotorFlameGuard());
                campaignStarter.AddBehavior(new SotorVampireLordFeeding());
                campaignStarter.AddBehavior(new SotorRivalLich());
                campaignStarter.AddBehavior(new SotorLichBarrowTips());
                campaignStarter.AddBehavior(new SotorKeepInfiltrationBehavior());
                campaignStarter.AddBehavior(new SotorServantBehavior());
                campaignStarter.AddBehavior(new SotorCalibanBehavior());
                campaignStarter.AddBehavior(new SotorServantRoadsBehavior());
                campaignStarter.AddBehavior(new SotorServantInterludeBehavior());
                campaignStarter.AddBehavior(new SotorServantCompanionBehavior());
                SotorLog.Info("Mythic Quests: undead lords, the mythic paths and menus, the Blood Kiss, the rescue and the Blood Keep registered.");
            }
        }

        public override void OnMissionBehaviorInitialize(Mission mission)
        {

            mission.AddMissionBehavior(new Items.SotorFireBallsFlameLogic());

            mission.AddMissionBehavior(new SotorMythicGiftsMissionLogic());

            mission.AddMissionBehavior(new SotorCrowdAnimator());

            mission.AddMissionBehavior(new AbilitySystem.SotorTrollSmashMissionLogic());

            mission.AddMissionBehavior(new AbilitySystem.Missions.SotorRowanChains());

            mission.AddMissionBehavior(new AbilitySystem.Missions.SotorHideoutStones());

            mission.AddMissionBehavior(new AbilitySystem.Missions.SotorRivalLichBattle());

            mission.AddMissionBehavior(new AbilitySystem.Missions.SotorServantClaimFight());

            mission.AddMissionBehavior(new AbilitySystem.Missions.SotorFlameFullHealth());

            mission.AddMissionBehavior(new AbilitySystem.Missions.SotorCountessMist());

            if (AbilitySystem.Missions.SotorNativePrisonBreak.IsOurs(mission))
                mission.AddMissionBehavior(new AbilitySystem.Missions.SotorNativePrisonBreakLogic());
        }

        private static void FillHooks()
        {
            var h = typeof(SotorMythicHooks);

            SotorMythicHooks.IsLich = SotorMythicPathBehavior.IsLich;
            SotorMythicHooks.IsVampire = SotorMythicPathBehavior.IsVampire;
            SotorMythicHooks.OnLichPath = SotorMythicPathBehavior.OnLichPath;
            SotorMythicHooks.WalksAscension = SotorMythicPathBehavior.WalksAscension;
            SotorMythicHooks.HasBlastOfAgony = SotorMythicPathBehavior.HasBlastOfAgony;
            SotorMythicHooks.HasSanctum = () => !string.IsNullOrEmpty(SotorMythicPathBehavior.Current?.SanctumId);
            SotorMythicHooks.BloodFlag = key => SotorBloodPath.Flag(key);
            SotorMythicHooks.SetBloodFlag = key => SotorBloodPath.SetFlag(key);
            SotorMythicHooks.VampireUpgradeOpen = VampireUpgradeOpen;
            SotorMythicHooks.OnStudied = SotorMythicPathBehavior.OnStudied;

            SotorMythicHooks.RitesCheaper = () => SotorMythicPathBehavior.Current?.Get(SotorMythicRewards.KRitesCheaper) > 0;
            SotorMythicHooks.CanFeed = hero => SotorMythicPathBehavior.Current?.CanFeed(hero) == true;
            SotorMythicHooks.CanHoldRites = hero => SotorMythicPathBehavior.Current?.CanHoldRites(hero) == true;
            SotorMythicHooks.AscensionBatchesPerHour = AscensionBatchesPerHour;
            SotorMythicHooks.OnFed = killed => SotorMythicPathBehavior.Current?.OnFed(killed);
            SotorMythicHooks.OnPrisonersSacrificed = killed => SotorMythicPathBehavior.Current?.OnPrisonersSacrificed(killed);
            SotorMythicHooks.LordAltarState = hero =>
            {
                var paths = SotorMythicPathBehavior.Current;
                if (paths == null) return 0;
                var state = paths.LordAltarState(hero);
                return state == SotorMythicPathBehavior.LordAltar.Hidden ? 0 : state == SotorMythicPathBehavior.LordAltar.First ? 1 : 2;
            };
            SotorMythicHooks.FirstLordBlock = hero => SotorMythicPathBehavior.Current?.FirstLordBlock(hero);
            SotorMythicHooks.CanRaiseLords = hero => SotorMythicPathBehavior.Current?.CanRaiseLords(hero) == true;
            SotorMythicHooks.RaiseLordHidden = (lord, where) => SotorUndeadLordsBehavior.Current != null && SotorUndeadLordsBehavior.Current.RaiseHidden(lord, where);
            SotorMythicHooks.RaiseLord = (lord, where) => SotorUndeadLordsBehavior.Current != null && SotorUndeadLordsBehavior.Current.Raise(lord, where);
            SotorMythicHooks.NoteFirstLord = lord => SotorMythicPathBehavior.Current?.NoteFirstLord(lord);
            SotorMythicHooks.OnLordSacrificed = (lord, risen) => SotorMythicPathBehavior.Current?.OnLordSacrificed(lord, risen);

            SotorMythicHooks.IsSanctum = SotorMythicMenus.IsSanctum;
            SotorMythicHooks.IsLair = SotorMythicMenus.IsLair;
            SotorMythicHooks.WantsGraveyard = SotorMythicMenus.WantsGraveyard;
            SotorMythicHooks.IsSanctumClaimFight = mapEvent => mapEvent != null && mapEvent == SotorMythicMenusBehavior.SanctumClaimFight;
            SotorMythicHooks.SanctumClaimLootShare = SotorMythicMenusBehavior.SanctumClaimLootShare;
            SotorMythicHooks.SanctumClaimHoardShare = SotorMythicMenusBehavior.SanctumClaimHoardShare;
            SotorMythicHooks.SanctumDeadOpen = () => SotorMythicRewards.SanctumDeadOpen;
            SotorMythicHooks.OpenSanctumDead = SotorMythicRewards.OpenSanctumDead;

            SotorMythicHooks.NoArmourPenalty = SotorMythicGifts.NoArmourPenalty;
            SotorMythicHooks.RegenFactor = SotorMythicGifts.RegenFactor;
            SotorMythicHooks.MaxWindsFactor = SotorMythicGifts.MaxWindsFactor;
            SotorMythicHooks.RaiseChanceBonus = SotorMythicGifts.RaiseChanceBonus;
            SotorMythicHooks.HasLichGifts = SotorMythicGifts.HasLichGifts;
            SotorMythicHooks.IsVampireTroop = c => SotorMythicGifts.IsVampireTroop(c);

            SotorMythicHooks.IsUnbreakableHero = c => c != null && (c.StringId == SotorMentorDialogs.VampireId
                || c.StringId == SotorMentorHeroes.CountessId || c.StringId == AbilitySystem.Missions.SotorVampireHouse.RowanId
                || (c as CharacterObject)?.OriginalCharacter?.StringId == AbilitySystem.Missions.SotorVampireHouse.RowanId
                || c.StringId == SotorMentorDialogs.VisitingLichId || SotorRivalLich.IsCompany(c)

                || SotorMythicGifts.IsUndeadHero((c as CharacterObject)?.HeroObject));

            SotorMythicHooks.AlwaysKnockedOut = c => SotorRivalLich.IsCompany(c) || AbilitySystem.Missions.SotorKeepInfiltration.SparesHero(c)
                                                     || AbilitySystem.Missions.SotorKeepApproach.SparesHero(c)
                                                     || (c != null && c.StringId == SotorMentorHeroes.VeiledLichId)
                                                     || AbilitySystem.Missions.SotorRedWedding.SparesHero(c) || AbilitySystem.Missions.SotorKeepRoad.SparesHero(c)

                                                     || AbilitySystem.Missions.SotorPrisonBreak.SparesHero(c)
                                                     || AbilitySystem.Missions.SotorPrisonBreakExtras.SparesHero(c)

                                                     || (SotorServant.IsServant(c) && !SotorServantInterlude.ServantMortal)
                                                     || (c != null && c.StringId == SotorServantFlame.Id && SotorServantFlame.Protected)

                                                     || (c != null && c.StringId == SotorMentorHeroes.CalibanId);
            SotorMythicHooks.TroopPhysicalDamage = SotorMythicGifts.TroopPhysicalDamage;
            SotorMythicHooks.TroopPhysicalResist = SotorMythicGifts.TroopPhysicalResist;
            SotorMythicHooks.TroopKillHeal = SotorMythicGifts.TroopKillHeal;
            SotorMythicHooks.FuryKillHeal = SotorMythicGifts.FuryKillHeal;
            SotorMythicHooks.PathSpellbookRows = SotorMythicGifts.SpellbookRows;
            SotorMythicHooks.IsUndeadCreature = SotorMythicGifts.IsUndeadCreature;

            SotorMythicHooks.IsMythicHero = h => h != null && (SotorMythicGifts.IsLichId(h.StringId) || h.StringId == SotorMentorHeroes.CalibanId
                                                              || SotorMythicGifts.KindOf(h) == SotorMythicGifts.UndeadKind.LesserLich);

            SotorMythicHooks.CastsAsLich = c => c != null && c.StringId == SotorMentorHeroes.CalibanId
                                                && AbilitySystem.Missions.SotorCalibanSanctum.Current == null;
            SotorMythicHooks.LichLikeAbilities = c => c != null && c.StringId == SotorMentorHeroes.CalibanId ? SotorCaliban.CasterKit() : null;

            SotorMythicHooks.AddInnateAttack = (agent, amps) =>
            {
                SotorMythicGifts.AddInnateAttack(agent, amps);
                AbilitySystem.SotorTroll.AddInnateAttack(agent, amps);
            };
            SotorMythicHooks.AddInnateResist = (agent, resists) =>
            {
                SotorMythicGifts.AddInnateResist(agent, resists);
                AbilitySystem.SotorTroll.AddInnateResist(agent, resists);
            };
            SotorMythicHooks.SpellFactor = (agent, type) =>
                SotorMythicGifts.SpellFactor(agent, type) * AbilitySystem.SotorTroll.SpellFactor(agent, type);
            SotorMythicHooks.IsTroll = AbilitySystem.SotorTroll.IsTroll;
            SotorMythicHooks.TrollAttackSpeed = AbilitySystem.SotorTroll.AttackSpeed;

            SotorMythicHooks.SneakBossCap = () => SotorHunterHideoutPatches.HunterFightNow ? SotorHunterHideoutPatches.BossWave : 0f;
            SotorMythicHooks.MoveBonus = SotorMythicGifts.MoveBonus;
            SotorMythicHooks.AttackBonus = SotorMythicGifts.AttackBonus;

            SotorMythicHooks.CastingHeld = a => AbilitySystem.Missions.SotorCountessReturns.HoldsCasting(a)
                                                || AbilitySystem.Missions.SotorServantClaimFight.HoldsCasting(a)

                                                || AbilitySystem.Missions.SotorKeepInfiltration.HoldsCasting(a)

                                                || AbilitySystem.Missions.SotorServantChase.HoldsCasting(a)

                                                || AbilitySystem.Missions.SotorServantTrialCourt.HoldsCasting(a)

                                                || AbilitySystem.Missions.SotorBloodKeepMission.HoldsCasting(a);

            SotorMythicHooks.BarrowBossOverride = SotorServant.BossOf;
            SotorMythicHooks.IsBarrowBoss = agent => agent != null && SotorServant.IsServant(agent.Character);
            SotorMythicHooks.UpgradeLocked = SotorBloodKeepUpgradeLock.IsLocked;
            SotorMythicHooks.UpgradeNeedsKnighthood = SotorBloodKeepUpgradeLock.NeedsKnighthood;

            SotorMythicHooks.IsUndeadLord = SotorUndeadLordsBehavior.IsUndead;
            SotorMythicHooks.IsUndeadLordAgent = SotorUndeadLordsBehavior.IsUndeadAgent;
            SotorMythicHooks.HasSkeletonRace = SotorUndeadLordsBehavior.HasSkeletonRace;
            SotorMythicHooks.IsRegalia = SotorMythicTransform.IsRegalia;

            SotorMythicHooks.SpellsOn = m => SotorVampireHouse.SpellsOn(m) || AbilitySystem.Missions.SotorBloodKeepMission.SpellsOn(m)
                                             || AbilitySystem.Missions.SotorTownStealth.SpellsOn(m) || AbilitySystem.Missions.SotorKeepInfiltration.SpellsOn(m)
                                             || AbilitySystem.Missions.SotorKeepApproach.SpellsOn(m) || AbilitySystem.Missions.SotorKeepRoad.SpellsOn(m)
                                             || AbilitySystem.Missions.SotorPrisonBreak.SpellsOn(m)
                                             || AbilitySystem.Missions.SotorNativePrisonBreak.SpellsOn(m);

            SotorMythicHooks.BansMagic = m => SotorGravemootRound.BansMagic(m) || AbilitySystem.Missions.SotorVampireHouse.SparBansMagic(m)
                                             || AbilitySystem.Missions.SotorKeepSpar.BansMagic(m);
            SotorMythicHooks.IsMythicMission = mission => mission?.GetMissionBehavior<SotorMythicBaseMission>() != null;
            SotorMythicHooks.AgentSize = SotorGravemootMarket.SizeFor;
            SotorMythicHooks.Loaded = true;
            SotorLog.Info($"Mythic Quests: the base's hooks filled ({h.Name}).");
        }

        private static bool VampireUpgradeOpen(Hero hero, string which)
        {
            if (hero == null || hero != Hero.MainHero || !SotorBloodPath.OnPath) return false;
            switch (which)
            {
                case "Feral": return SotorBloodPath.Step >= SotorBloodPath.Rescue;
                case "Martialle": return SotorBloodPath.Step >= SotorBloodPath.KeepOurs;
                case "MasterOfTheDead": return SotorBloodPath.Step >= SotorBloodPath.Furnished;
                case "DreadKnight": return SotorBloodPath.Step >= SotorBloodPath.Furnished;
                case "AvatarOfDeath": return SotorBloodPath.Flag(SotorBloodPath.KRoyalDone);
                case "DoomRider": return SotorBloodPath.Flag(SotorBloodPath.KGrandMaster);
                case "GrandMaster": return SotorBloodPath.Flag(SotorBloodPath.KGrandMaster);
                default: return false;
            }
        }

        private static int AscensionBatchesPerHour()
        {
            var b = SotorMythicPathBehavior.Current;
            if (b == null || b.Path != SotorPath.Lich) return 1;
            if (b.Step == SotorPathStep.Risen) return 4;
            if (b.Step != SotorPathStep.Accepted) return 1;
            if (b.Stage >= SotorMythicPathBehavior.LichPhylactery) return 3;
            if (b.Stage >= SotorMythicPathBehavior.LichLords) return 2;
            return 1;
        }
    }
}
