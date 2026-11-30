using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
#if BL13
using SotorSpawnLogic = TaleWorlds.MountAndBlade.MissionAgentSpawnLogic;
#else
using SotorSpawnLogic = TaleWorlds.MountAndBlade.DefaultBattleMissionAgentSpawnLogic;
#endif
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SandBox.Objects.Usables;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.TroopSuppliers;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers.Logic;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public static class SotorBloodKeepSiege
    {
        public const string TownScene = "sotor_vampire_town";

        public const string StreetsScene = "sotor_vampire_town_streets";

        private const string Levels = "level_3 siege";

        private const float NightHour = 23f;

        internal const string TownNightAtmosphere = "sotor_vampire_town_night";

        internal const string TownStealthAtmosphere = "sotor_vampire_town_stealth_night";

        internal static void TownNight(Mission mission, string where, string atmosphere = TownNightAtmosphere)
        {
            try
            {
                mission?.Scene?.SetAtmosphereWithName(atmosphere);
                SotorLog.Info($"Blood Keep town: {where} at night ({atmosphere}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep town: {where}'s night ({atmosphere}) failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static Mission Open()
        {
            MapEvent mapEvent = MobileParty.MainParty?.MapEvent;
            if (mapEvent == null)
            {
                SotorLog.Warn("Blood Keep siege: no battle to open.");
                return null;
            }
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(TownScene, Levels, false, DecalAtlasGroup.All);

            AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
            if (rec.PlayingInCampaignMode)
            {
                atmosphere.TimeInfo.TimeOfDay = NightHour;
                rec.AtmosphereOnCampaign = atmosphere;
            }
            BattleSideEnum playerSide = mapEvent.PlayerSide;
            bool playerAttacks = playerSide == BattleSideEnum.Attacker;

            Hero elderHero = CampaignBehaviors.SotorMentorHeroes.Elder(false);
            bool elderLeads = playerAttacks && elderHero != null && SotorBloodKeep.B?.ElderHostParty != null;
            bool sergeant = elderLeads || mapEvent.IsPlayerSergeant();
            SotorBloodKeepSiegeController.ElderLeads = elderLeads;
            bool inArmy = MobileParty.MainParty.Army != null;
            List<string> heroes = Helpers.HeroHelper.OrderHeroesOnPlayerSideByPriority(false, false);

            var attackerName = elderLeads ? elderHero.Name : mapEvent.AttackerSide?.LeaderParty?.LeaderHero?.Name;
            var defenderName = mapEvent.DefenderSide?.LeaderParty?.LeaderHero?.Name;
            var defenderEngines = new List<MissionSiegeWeapon>
            {
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.Ballista),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.Ballista),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.FireCatapult),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.FireCatapult),
            };

            var attackerEngines = new List<MissionSiegeWeapon>
            {
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.Ram),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.SiegeTower),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.SiegeTower),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.FireOnager),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.FireOnager),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.Trebuchet),
                MissionSiegeWeapon.CreateDefaultWeapon(DefaultSiegeEngineTypes.Trebuchet),
            };
            SotorLog.Info($"Blood Keep siege: opening {TownScene} ({Levels}) as a siege; you are the {playerSide}, "
                          + $"{mapEvent.GetNumberOfInvolvedMen(BattleSideEnum.Attacker)} attackers vs {mapEvent.GetNumberOfInvolvedMen(BattleSideEnum.Defender)} defenders; "
                          + "defenders 2 ballistae + 2 fire catapults, attackers a ram + 2 siege towers + 2 fire onagers + 2 trebuchets.");
            Mission opened = MissionState.OpenNew("SiegeMissionWithDeployment", rec, mission =>
            {
                var suppliers = new IMissionTroopSupplier[]
                {
                    new PartyGroupTroopSupplier(mapEvent, BattleSideEnum.Defender, null, null),
                    new PartyGroupTroopSupplier(mapEvent, BattleSideEnum.Attacker, null, null),
                };
                return new List<MissionBehavior>
                {
                    new BattleSpawnLogic("battle_set"),
                    new MissionOptionsComponent(),
                    new CampaignMissionComponent(),
                    new BattleEndLogic(),
                    new BattleReinforcementsSpawnController(),
                    new MissionCombatantsLogic(mapEvent.InvolvedParties, PartyBase.MainParty,
                        mapEvent.GetLeaderParty(BattleSideEnum.Defender), mapEvent.GetLeaderParty(BattleSideEnum.Attacker),
                        Mission.MissionTeamAITypeEnum.Siege, sergeant),
                    new SiegeMissionPreparationHandler(false, false, new[] { 1f, 1f }, true),
                    new SandBox.Missions.MissionLogics.SandBoxSiegeMissionSpawnHandler(),
                    new SotorBloodKeepSiegeController(),
                    new SotorSpawnLogic(suppliers, playerSide, Mission.BattleSizeType.Siege),
                    new BattlePowerCalculationLogic(),
                    new BattleObserverMissionLogic(),
                    new BattleAgentLogic(),
                    new BattleSurgeonLogic(),
                    new MountAgentLogic(),
                    new BannerBearerLogic(),
                    new AgentHumanAILogic(),
                    new AmmoSupplyLogic(new List<BattleSideEnum> { BattleSideEnum.Defender }),
                    new AgentVictoryLogic(),
                    new AssignPlayerRoleInTeamMissionController(!sergeant, sergeant, inArmy, heroes),
                    new SandboxGeneralsAndCaptainsAssignmentLogic(attackerName, defenderName, null, null, false),
#if !(BL13 || BL14)

                    new SotorBloodKeepStandInClear(),
#endif
                    new MissionAgentPanicHandler(),
                    new MissionBoundaryPlacer(),
                    new MissionBoundaryCrossingHandler(10f),
                    new AgentMoraleInteractionLogic(),
                    new HighlightsController(),
                    new BattleHighlightsController(),
                    new EquipmentControllerLeaveLogic(),
                    new MissionSiegeEnginesLogic(defenderEngines, attackerEngines),
                    new SiegeDeploymentHandler(playerAttacks),
                    new SiegeDeploymentMissionController(playerAttacks),
                }.ToArray();
            }, true, true);
            opened?.SetPlayerCanTakeControlOfAnotherAgentWhenDead();
            return opened;
        }
    }

#if !(BL13 || BL14)

    public class SotorBloodKeepStandInClear : MissionLogic
    {
        public override void OnBattleSideSpawned(BattleSideEnum side)
        {
            base.OnBattleSideSpawned(side);
            try { Mission.GetMissionBehavior<SotorBloodKeepSiegeController>()?.ClearStandIn(side); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep siege: the stand-in general could not be set aside ({ex.GetType().Name}): {ex.Message}"); }
        }
    }
#endif

    public class SotorBloodKeepSiegeController : MissionLogic
    {
        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            SotorGraveyardMountPatch.SuppressPlayerMount = true;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            SotorGraveyardMountPatch.SuppressPlayerMount = false;
            SotorNecromanticChampionHelper.ClearPiecesFor();
            ElderLeads = false;
            if (_yours?.AI != null) try { _yours.AI.OnActiveBehaviorChanged -= OnYourOrders; } catch { }

            if (!_reported) ReportBattle();
        }

        public override void AfterStart()
        {
            MapEvent mapEvent = MapEvent.PlayerMapEvent;
            if (mapEvent != null)
                SotorLog.Info($"Blood Keep siege: {mapEvent.GetNumberOfInvolvedMen(BattleSideEnum.Attacker)} attackers and "
                              + $"{mapEvent.GetNumberOfInvolvedMen(BattleSideEnum.Defender)} defenders left; native's battle size and waves spawn them.");

            SotorBloodKeepSiege.TownNight(Mission, "the Blood Keep's assault", SotorBloodKeepSiege.TownStealthAtmosphere);
        }

        private readonly Dictionary<string, int> _fled = new Dictionary<string, int>();
        private readonly HashSet<Agent> _panicked = new HashSet<Agent>();

        public override void OnAgentPanicked(Agent affectedAgent)
        {
            base.OnAgentPanicked(affectedAgent);
            if (affectedAgent == null) return;
            _panicked.Add(affectedAgent);
            BasicCharacterObject who = affectedAgent.Character;
            if (who != null && (who.IsHero || SotorMythicGifts.IsVampireTroop(who)))
                SotorLog.Info($"Blood Keep siege: {affectedAgent.Name} ({who.StringId}, {affectedAgent.Team?.Side}) PANICKED at morale {affectedAgent.GetMorale():0.0}.");
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);

            if (affectedAgent != null && affectedAgent == _elder && Mission.PlayerTeam?.GeneralAgent == _elder)
            {
                Mission.PlayerTeam.GeneralAgent = null;
                SotorLog.Info($"Blood Keep siege: the Elder is down ({agentState}); his orders stop.");
            }
            if (agentState != AgentState.Routed || affectedAgent == null || !affectedAgent.IsHuman) return;
            string why = _panicked.Contains(affectedAgent) ? "panic" : "retreat";
            string key = $"{affectedAgent.Team?.Side}|{affectedAgent.Character?.StringId}|{why}";
            _fled[key] = _fled.TryGetValue(key, out int n) ? n + 1 : 1;
        }

        private sealed class EngineWatch
        {
            public RangedSiegeWeapon Weapon;
            public string Name;
            public RangedSiegeWeapon.WeaponState Last;
            public int Shots;
            public bool Manned;
        }

        private readonly List<EngineWatch> _engines = new List<EngineWatch>();
        private bool _enginesFound;

        private void WatchEngines()
        {
            if (!_enginesFound)
            {
                _enginesFound = true;
                foreach (RangedSiegeWeapon w in Mission.MissionObjects.OfType<RangedSiegeWeapon>())
                    _engines.Add(new EngineWatch { Weapon = w, Name = $"{w.Side} {w.GetType().Name}", Last = w.State });
                SotorLog.Info($"Blood Keep siege: {_engines.Count} ranged engines on the field: {string.Join(", ", _engines.Select(e => e.Name))}.");
            }
            foreach (EngineWatch e in _engines)
            {
                RangedSiegeWeapon w = e.Weapon;
                if (w == null || w.IsDeactivated) continue;
                if (!e.Manned && w.StandingPoints != null && w.StandingPoints.Any(sp => sp != null && sp.HasUser)) e.Manned = true;
                RangedSiegeWeapon.WeaponState state = w.State;
                if (state != e.Last)
                {
                    if (state == RangedSiegeWeapon.WeaponState.Shooting) e.Shots++;
                    e.Last = state;
                }
            }
        }

        private void ReportBattle()
        {
            try
            {
                foreach (var side in _fled.Keys.Select(k => k.Split('|')[0]).Distinct())
                {
                    var parts = _fled.Where(kv => kv.Key.StartsWith(side + "|")).OrderByDescending(kv => kv.Value)
                        .Select(kv => { string[] f = kv.Key.Split('|'); return $"{kv.Value}x {f[1]} ({f[2]})"; });
                    SotorLog.Info($"Blood Keep siege: fled the field, {side}: {string.Join(", ", parts)}.");
                }
                if (_fled.Count == 0) SotorLog.Info("Blood Keep siege: nobody fled the field.");
                foreach (EngineWatch e in _engines)
                    SotorLog.Info($"Blood Keep siege: engine {e.Name}: {(e.Manned ? "manned" : "never manned")}, {e.Shots} shot(s){(e.Weapon != null && e.Weapon.IsDestroyed ? ", destroyed" : "")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep siege: the battle report failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionResultReady(MissionResult missionResult)
        {
            base.OnMissionResultReady(missionResult);
            ReportBattle();
            _reported = true;
        }

        private bool _reported;

        private float _captainsIn = 2f;
        private readonly HashSet<Agent> _captains = new HashSet<Agent>();

        private void MakeCaptains()
        {
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || a.Character?.StringId != SotorWitchHunters.InquisitorId || _captains.Contains(a)) continue;
                Formation f = a.Formation;
                if (f == null) continue;
                if (f.Captain != null && f.Captain.IsActive() && f.Captain != a)
                {
                    Formation free = a.Team?.FormationsIncludingEmpty?.FirstOrDefault(o => o != null && o != f && o.CountOfUnits > 0
                                                                                         && (o.Captain == null || !o.Captain.IsActive()));
                    if (free == null) continue;
                    a.Formation = free;
                    f = free;
                }
                f.Captain = a;
                _captains.Add(a);
                SotorLog.Info($"Blood Keep siege: an Inquisitor leads the hunters' {f.FormationIndex} ({f.CountOfUnits} men).");
            }
        }

        private const float CountessWindsPerSecond = 1f;

        internal const float CountessWinds = SotorSpellcraftHelper.BaseMaxWinds + SotorSpellcraftHelper.MaxWindsPerSpellcraftPoint * SotorMentorHeroes.CountessSpellcraft;
        private bool _countessTried;
        private Agent _countess;
        private float _windsIn = 1f;

        public override void OnDeploymentFinished()
        {
            base.OnDeploymentFinished();
            try { SpawnCountess(); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep siege: the Countess could not join ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void SpawnCountess()
        {
            if (_countessTried) return;
            _countessTried = true;
            SotorMentorHeroes.Countess();
            CharacterObject countess = SotorGravemootPreview.Character(SotorMentorHeroes.CountessId);
            PartyBase elderParty = SotorBloodKeep.B?.ElderHostParty?.Party;
            if (countess == null || elderParty == null)
            {
                SotorLog.Warn($"Blood Keep siege: no Countess ({(countess == null ? "no character" : "no Elder's host in the battle")}).");
                return;
            }
            BattleSideEnum side = MapEvent.PlayerMapEvent?.PlayerSide ?? BattleSideEnum.Attacker;
            Agent near = Mission.Agents.FirstOrDefault(a => a != null && a.IsActive() && a.IsHuman && a.Origin?.BattleCombatant == elderParty)
                         ?? Mission.Agents.FirstOrDefault(a => a != null && a.IsActive() && a.IsHuman && !a.IsMainAgent && a.Team != null && a.Team.Side == side);
            if (near == null)
            {
                SotorLog.Warn("Blood Keep siege: no one on your side to stand the Countess beside.");
                return;
            }
            Vec2 face = near.LookDirection.AsVec2;
            if (face.LengthSquared < 0.01f) face = Vec2.Forward;
            face = face.Normalized();
            Vec3 at = near.Position - new Vec3(face.x, face.y, 0f) * 1.5f;
            var build = new AgentBuildData(new SotorGuestAgentOrigin(countess, elderParty))
                .Team(near.Team)
                .InitialPosition(at)
                .InitialDirection(face)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI);
            if (near.Formation != null) build.Formation(near.Formation);
            if (!countess.IsHero) build.BodyProperties(SotorVampireHouse.CountessBody(countess));
            _countess = Mission.SpawnAgent(build);
            if (_countess == null) return;
            bool casts = SotorApprenticeCaster.EquipSchool(_countess, SotorLores.LoreOfNecromancy, SpellCastingLevel.Master,
                new[] { SotorNecromanticChampionHelper.AbilityId }, CountessWinds);
            if (casts)
            {
                SotorDuelWizardAIComponent.FightLikeTheLich(_countess, 2f);
                SotorNecromanticChampionHelper.SetPiecesFor(_countess, SotorRogueNecromancer.MarshalPieces);
            }
            Hero hero = countess.IsHero ? countess.HeroObject : null;
            if (hero != null && hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
            SotorLog.Info($"Blood Keep siege: the Countess leads the Elder's host ({near.Team?.Side}, beside {near.Name}); "
                          + $"{(casts ? "Necromancy at Master and the Undead Marshal" : "no magic (see the caster log)")}, "
                          + $"{_countess.Health:0} hit points.");
            try { SpawnElder(near, elderParty, at, face); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep siege: the Elder could not join ({ex.GetType().Name}): {ex.Message}"); }
        }

        private Agent _elder;
        private SotorElderFury _elderFury;
        internal Agent ElderAgent => _elder;

        private void SpawnElder(Agent near, PartyBase elderParty, Vec3 countessAt, Vec2 face)
        {
            SotorMentorHeroes.Elder();
            CharacterObject elder = SotorGravemootPreview.Character(SotorMentorDialogs.VampireId);
            if (elder == null)
            {
                SotorLog.Warn("Blood Keep siege: no Elder (no character).");
                return;
            }
            Vec2 side = new Vec2(-face.y, face.x);
            Vec3 at = countessAt + new Vec3(side.x, side.y, 0f) * 1.5f;
            var build = new AgentBuildData(new SotorGuestAgentOrigin(elder, elderParty))
                .Team(near.Team)
                .InitialPosition(at)
                .InitialDirection(face)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI);
            if (near.Formation != null) build.Formation(near.Formation);
            _elder = Mission.SpawnAgent(build);
            if (_elder == null) return;

            _elderFury = SotorElderFury.Empower(_elder, "the assault");
            bool general = ElderLeads && near.Team != null && near.Team == Mission.PlayerTeam;
            if (general)
            {
                Mission.PlayerTeam.GeneralAgent = _elder;
                _elder.SetCanLeadFormationsRemotely(true);
                ListenToOrders();
            }
            SotorLog.Info($"Blood Keep siege: the Elder leads his host beside the Countess{(general ? " and commands your side (you lead only your formation)" : ElderLeads ? "; NOT the general: his host is not in your team" : "")}; {_elder.Health:0} hit points.");
        }

        internal static bool ElderLeads;

#if BL13 || BL14
        public override void OnBattleSideDeployed(BattleSideEnum side)
        {
            base.OnBattleSideDeployed(side);
            ClearStandIn(side);
        }
#endif

        internal void ClearStandIn(BattleSideEnum side)
        {
            Team mine = Mission.PlayerTeam;
            if (!ElderLeads || mine == null || side != mine.Side || mine.GeneralAgent == null || mine.GeneralAgent == _elder) return;
            SotorLog.Info($"Blood Keep siege: native's stand-in general {mine.GeneralAgent.Name} set aside for the Elder.");
            mine.GeneralAgent = null;
        }

        private Formation _yours;
        private float _lastCallout = -99f;

        private void ListenToOrders()
        {
            try
            {
                Agent main = Agent.Main;
                _yours = main == null ? null : Mission.PlayerTeam.FormationsIncludingEmpty.FirstOrDefault(f => f.PlayerOwner == main && f.CountOfUnits > 0);
                if (_yours?.AI == null)
                {
                    SotorLog.Info("Blood Keep siege: you lead no formation of your own; the Elder's orders go to the others.");
                    return;
                }
                _yours.AI.OnActiveBehaviorChanged += OnYourOrders;
                SotorLog.Info($"Blood Keep siege: you lead your {_yours.RepresentativeClass} ({_yours.CountOfUnits} men) under the Elder.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep siege: the orders could not be heard ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnYourOrders(Formation formation)
        {
            try
            {
                BehaviorComponent behavior = formation?.AI?.ActiveBehavior;
                if (behavior == null || behavior is BehaviorGeneral || behavior is BehaviorStop) return;
                float now = Mission.CurrentTime;
                if (now - _lastCallout < 3f) return;
                _lastCallout = now;
                bool attack = behavior is BehaviorAssaultWalls || behavior is BehaviorCharge || behavior is BehaviorTacticalCharge
                              || behavior is BehaviorSkirmish || behavior is BehaviorHorseArcherSkirmish;
                SoundEvent.PlaySound2D(SoundEvent.GetEventIdFromString(attack ? "event:/ui/mission/horns/attack" : "event:/ui/mission/horns/move"));
                if (_elder != null && _elder.IsActive())
                    _elder.MakeVoice(attack ? SkinVoiceManager.VoiceType.Charge : SkinVoiceManager.VoiceType.Advance,
                        SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
                SotorLog.Info($"Blood Keep siege: the Elder orders your {formation.RepresentativeClass}: {behavior.GetType().Name}.");
            }
            catch
            {

            }
        }

        public override void OnMissionTick(float dt)
        {
            if (!_countessTried) return;
            try { WatchEngines(); } catch { }
            _elderFury?.Tick(Mission);
            _captainsIn -= dt;
            if (_captainsIn <= 0f)
            {
                _captainsIn = 2f;
                try { MakeCaptains(); } catch (Exception ex) { SotorLog.Warn($"Blood Keep siege: the captains failed ({ex.GetType().Name}): {ex.Message}"); _captainsIn = 9999f; }
            }
            if (_countess == null || !_countess.IsActive()) return;
            _windsIn -= dt;
            if (_windsIn > 0f) return;
            _windsIn = 1f;
            try
            {
                Hero hero = _countess.GetHero();
                if (hero != null && hero.GetExtendedInfo() != null)
                {
                    float room = hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic();
                    if (room > 0f) hero.AddWindsOfMagic(Math.Min(room, CountessWindsPerSecond));
                }
                else if (SotorApprenticeWinds.IsTracked(_countess))
                {
                    SotorApprenticeWinds.Add(_countess, CountessWindsPerSecond);
                }
            }
            catch
            {

            }
        }
    }

    public class SotorGuestAgentOrigin : IAgentOriginBase
    {
        private readonly CharacterObject _troop;
        private readonly PartyBase _party;
        private Banner _banner;
        private readonly bool _thrown, _heavy, _shield, _spear;
        private readonly int _rank;

        public SotorGuestAgentOrigin(CharacterObject troop, PartyBase party)
        {
            _troop = troop;
            _party = party;
            _rank = MBRandom.RandomInt(10000);
            AgentOriginUtilities.GetDefaultTroopTraits(_troop, out _thrown, out _spear, out _shield, out _heavy);
        }

        public BasicCharacterObject Troop => _troop;
        bool IAgentOriginBase.HasThrownWeapon => _thrown;
        bool IAgentOriginBase.HasHeavyArmor => _heavy;
        bool IAgentOriginBase.HasShield => _shield;
        bool IAgentOriginBase.HasSpear => _spear;
        public bool IsUnderPlayersCommand => _party != null && (_party == PartyBase.MainParty || _party.Owner == Hero.MainHero || _party.MapFaction?.Leader == Hero.MainHero);
        public bool IsInSameArmyAsPlayer => false;
        public uint FactionColor => _party?.MapFaction?.Color ?? 0u;
        public uint FactionColor2 => _party?.MapFaction?.Color2 ?? 0u;
        public int Seed => Helpers.CharacterHelper.GetDefaultFaceSeed(_troop, _rank);
        public IBattleCombatant BattleCombatant => _party;
        public Banner Banner => _banner;
        public int UniqueSeed => _rank;
        public void SetWounded() { }
        public void SetKilled() { }
        public void SetRouted(bool isOrderRetreat) { }
        public void OnAgentRemoved(float agentHealth) { }
        void IAgentOriginBase.OnScoreHit(BasicCharacterObject victim, BasicCharacterObject formationCaptain, int damage, bool isFatal, bool isTeamKill, WeaponComponentData attackerWeapon) { }
        public void SetBanner(Banner banner) => _banner = banner;
        TroopTraitsMask IAgentOriginBase.GetTraitsMask() => AgentOriginUtilities.GetDefaultTraitsMask(this);
    }

    public partial class SotorBloodKeepMission : MissionLogic
    {
        public enum Visit { Fight, Arrival, Walk, Knighting }

        public enum Beat { None, Approach, PreTalk, Fighting, Yielded, HalderTalk, AfterHalder, ElderTalk, Following, Leaving, Lost }

        public const string SceneId = "sotor_blood_keep";
        internal const string MissionName = "SotorBloodKeep";

        internal static SotorBloodKeepMission Current;

        internal readonly Visit Mode;
        internal Beat Phase { get; private set; } = Beat.None;

        private Agent _player, _elder, _countess, _halder, _rowan, _smith, _merchant, _steward;
        private readonly List<Agent> _lords = new List<Agent>();
        private readonly List<Agent> _guards = new List<Agent>();
        private readonly List<Agent> _allies = new List<Agent>();
        private readonly List<Agent> _foes = new List<Agent>();
        private Agent _halderFoe;
        private StandingPoint _throneSeat;
        private readonly Dictionary<Agent, float> _walking = new Dictionary<Agent, float>();

        internal static Agent ElderAgent => Current?._elder;
        internal static Agent CountessAgent => Current?._countess;
        internal static Agent HalderAgent => Current?._halder;
        internal static Agent RowanAgent => Current?._rowan;
        internal static Agent SmithAgent => Current?._smith;
        internal static Agent MerchantAgent => Current?._merchant;
        internal static Agent StewardAgent => Current?._steward;
        internal static IEnumerable<Agent> LordAgents => Current != null ? (IEnumerable<Agent>)Current._lords : Array.Empty<Agent>();
        internal static Agent AnyLord => Current?._lords.FirstOrDefault(a => a != null && a.IsActive());
        internal static Agent AnyWitness => AnyLord ?? Current?._guards.FirstOrDefault(a => a != null && a.IsActive());
        internal static Visit? CurrentVisit => Current?.Mode;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        private static bool _fightAsked, _followAsked, _ceremonyEndAsked;
        private static int _halderChoice;

        internal static void AskFight() => _fightAsked = true;
        internal static void ChooseExecute() => _halderChoice = 1;
        internal static void ChooseTurn() => _halderChoice = 2;
        internal static void AskFollow() => _followAsked = true;
        internal static void AskEndCeremony() => _ceremonyEndAsked = true;

        public SotorBloodKeepMission(Visit mode)
        {
            Mode = mode;
            Current = this;
            SotorBloodKeepWalk.Current = this;
            _fightAsked = _followAsked = _ceremonyEndAsked = false;
            _halderChoice = 0;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();

            if (_fade != 0) try { FadeIn(0.05f); } catch { }
            try { _storyFight?.End(); } catch { }
            if (Current == this) Current = null;
            if (SotorBloodKeepWalk.Current == this) SotorBloodKeepWalk.Current = null;
            try
            {
                Agent main = _player;
                if (main != null && main.IsActive()) main.SetMortalityState(Agent.MortalityState.Mortal);
            }
            catch { }
        }

        public static Visit EntryVisit()
        {
            if (SotorBloodPath.Step < SotorBloodPath.KeepOurs) return Visit.Arrival;
            if (SotorBloodPath.Step == SotorBloodPath.KeepOurs && SotorBloodKeep.IsDusk) return Visit.Knighting;
            return Visit.Walk;
        }

        internal const int MostCrew = 20;
        private static List<(CharacterObject Who, int Count)> _crew;

        public static void PickCrew(MenuCallbackArgs args)
        {
            try
            {
                Hero rowan = SotorBloodKeep.RowanJoined ? SotorBloodKeep.RowanHero : null;
                var full = TroopRoster.CreateDummyTroopRoster();
                var initial = TroopRoster.CreateDummyTroopRoster();
                full.AddToCounts(CharacterObject.PlayerCharacter, 1);
                initial.AddToCounts(CharacterObject.PlayerCharacter, 1);
                int picked = 1;
                var mine = MobileParty.MainParty.MemberRoster.GetTroopRoster()
                    .Where(e => e.Character != null && !e.Character.IsPlayerCharacter && (rowan == null || e.Character.HeroObject != rowan))
                    .OrderByDescending(e => e.Character.IsHero).ThenByDescending(e => e.Character.Tier).ToList();
                foreach (TroopRosterElement e in mine)
                {
                    int healthy = e.Character.IsHero ? (e.Character.HeroObject?.IsWounded == true ? 0 : 1) : e.Number - e.WoundedNumber;
                    if (healthy <= 0) continue;
                    full.AddToCounts(e.Character, healthy);
                    int take = Math.Min(healthy, MostCrew - picked);
                    if (take <= 0) continue;
                    initial.AddToCounts(e.Character, take);
                    picked += take;
                }
                SotorGraveyardBehavior.InvokeOpenTroopSelection(args.MenuContext, full, initial, c => !c.IsPlayerCharacter, OnCrewPicked, MostCrew, 1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the crew picker failed ({ex.GetType().Name}): {ex.Message}; your companions come.");
                _crew = null;
                Open(Visit.Fight);
            }
        }

        private static void OnCrewPicked(TroopRoster selected)
        {
            _crew = selected.GetTroopRoster().Where(e => e.Character != null && !e.Character.IsPlayerCharacter && e.Number > 0)
                .Select(e => (e.Character, e.Number)).ToList();
            SotorLog.Info($"Blood Keep: your crew for the Arch Lector: {_crew.Sum(c => c.Count)} men ({string.Join(", ", _crew.Select(c => $"{c.Count}x {c.Who.StringId}"))}).");
            Open(Visit.Fight);
        }

        public static Mission Open(Visit visit)
        {
            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Countess();

            string scene = FightSceneId;
            string levels = "";
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(scene, levels, false, DecalAtlasGroup.All);
            float hour = visit == Visit.Fight ? 22f : visit == Visit.Knighting ? 20.5f : -1f;
            if (hour >= 0f)
            {
                AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
                if (rec.PlayingInCampaignMode)
                {
                    atmosphere.TimeInfo.TimeOfDay = hour;
                    rec.AtmosphereOnCampaign = atmosphere;
                }
            }
            SotorLog.Info($"Blood Keep: opening the {visit} visit ({scene}, levels \"{levels}\").");
            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new MissionConversationLogic(),
                new AgentHumanAILogic(),
                new SotorBloodKeepMission(visit),
                new SotorKeepSpar(),
            }.ToArray(), true, true);
        }

        private static readonly Vec3 Throne = new Vec3(23.91f, 67.03f, 21.47f);
        private static readonly Vec2 HallAxis = new Vec2(1f, 0f);
        private static readonly Vec2 HallSide = new Vec2(0f, 1f);
        private static readonly Vec3 HallPlayer = new Vec3(29.26f, 66.99f, 21.50f);
        private static readonly Vec3 ElderStand = new Vec3(26.0f, 67.0f, 21.58f);
        private static readonly Vec3 KnightingPlayer = new Vec3(28.0f, 67.0f, 21.50f);
        private static readonly Vec3 CountessNearThrone = new Vec3(25.8f, 69.2f, 21.50f);
        private static readonly Vec3 HalderNearThrone = new Vec3(26.1f, 70.2f, 21.48f);
        private static readonly Vec3 CountessArrival = new Vec3(27.0f, 68.6f, 21.48f);
        private static readonly Vec3 HalderArrival = new Vec3(26.8f, 65.4f, 21.56f);
        private static readonly Vec3 RowanHall = new Vec3(30.4f, 65.4f, 21.51f);

        private static readonly Vec3 Library = new Vec3(28.4f, 77.6f, 22.09f);
        private static readonly Vec3 LibraryBeside = new Vec3(29.2f, 76.8f, 22.08f);
        private static readonly Vec2 LibraryFacing = new Vec2(-0.45f, -0.89f);

        private const string CountessSeatName = "seat_countess";
        private const float CountessLift = 0.12f;
        private static readonly Vec3 CouchBeside = new Vec3(34.6f, 68.2f, 21.62f);
        private static readonly Vec2 CouchBesideFacing = new Vec2(-1f, 0.15f);

        private static readonly Vec3 SmithSpot = new Vec3(57.4f, 77.8f, 0.33f);
        private static readonly Vec2 SmithFacing = new Vec2(-1f, 0.15f);
        private static readonly Vec3 MerchantSpot = new Vec3(40.3f, 73.5f, 9.40f);
        private static readonly Vec2 MerchantFacing = new Vec2(0.2f, 1f);
        private static readonly Vec3 StewardSpot = new Vec3(26.4f, 64.7f, 21.63f);

        private static readonly Vec3 RowanYard = new Vec3(55.5f, 80.4f, 0.32f);

        internal const string SpRowanSpar = "sp_rowan_spar", SpRowanSword = "sp_rowan_sword", SpRowanConfrontation = "sp_rowan_confrontation",
            SpCountessTalk = "sp_countess_talk", SpCountessLibrary = "sp_countess_library",
            SpSmith = "sp_blacksmith", SpMerchant = "sp_merchant", SpSteward = "sp_steward";
        internal const string BloodWarden = "sotor_blood_dragon", BloodKnight = "sotor_blood_dragon_knight",
            BloodExemplar = "sotor_blood_exemplar", BloodDragon = "sotor_blood_dragon_elite", Bloodsworn = "sotor_vampire_bloodsworn";

        internal static bool NamedSpot(Scene scene, string name, ref Vec3 at, ref Vec2 facing)
        {
            try
            {
                GameEntity e = scene?.FindEntityWithName(name);
                if (e == null) return false;
                MatrixFrame f = e.GetGlobalFrame();
                at = f.origin;
                if (f.rotation.f.AsVec2.LengthSquared > 0.0001f) facing = f.rotation.f.AsVec2.Normalized();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private Vec3 SpotOr(string name, Vec3 fallback, ref Vec2 facing)
        {
            Vec3 at = fallback;
            if (!NamedSpot(Mission.Scene, name, ref at, ref facing)) SotorLog.Warn($"Blood Keep: no spawner {name} in the keep; the old place is used.");
            return at;
        }

        private List<StandingPoint> UsePoints(string name = null, string tag = null)
        {
            var list = new List<StandingPoint>();
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (machine.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                bool hit = (name != null && machine.GameEntity.Name == name) || (tag != null && machine.GameEntity.HasTag(tag));
                if (hit) list.AddRange(machine.StandingPoints.Where(p => p != null));
            }
            return list;
        }

        private Agent OnPoint(CharacterObject who, StandingPoint point, Team team, bool civilian, string actions, Equipment outfit = null)
        {
            if (who == null || point == null) return null;
            MatrixFrame f = point.GameEntity.GetGlobalFrame();
            Agent a = Spawn(who, f.origin, f.rotation.f.AsVec2, team, civilian, null, outfit);
            if (a == null) return null;
            try { a.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
            SotorMythicBaseMission.GiveBandActions(a, actions);
            try { a.UseGameObject(point, -1); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {who.StringId} could not take its spot ({ex.GetType().Name}): {ex.Message}"); }
            return a;
        }

        private static CharacterObject Troop(string id) => Character(id);

        private static readonly (Vec3 At, Vec2 Facing)[] GuardSpots =
        {
            (new Vec3(36.2f, 64.9f, 21.60f), new Vec2(-1f, 0f)),
            (new Vec3(24.9f, 64.2f, 21.66f), new Vec2(1f, 0f)),
            (new Vec3(24.9f, 69.8f, 21.51f), new Vec2(1f, 0f)),
            (new Vec3(30.6f, 74.6f, 22.03f), new Vec2(0f, -1f)),
            (new Vec3(22.6f, 61.8f, 21.76f), new Vec2(1f, 0.3f)),
        };

        public const string FightSceneId = "sotor_blood_keep_throne";
        private static readonly Vec3 FightPlayer = new Vec3(55.05f, 51.61f, 0.01f);
        private static readonly Vec2 FightFacing = new Vec2(0f, 1f);
        private static readonly Vec3 CrewMuster = new Vec3(55.05f, 55.5f, 0.2f);
        private static readonly Vec3 HalderSpot = new Vec3(25.58f, 67.01f, 21.45f);
        private static readonly Vec2 HalderFacing = new Vec2(1f, 0f);
        private static readonly Vec3 BandMuster = new Vec3(24.8f, 67.0f, 21.45f);
        private static readonly Vec2 FightHallSide = new Vec2(0f, 1f);

        public const string HalderId = "sotor_wh_halder";

        private const float HalderHealthFactor = 5f, HalderYieldsAt = 0.1f, TalkReach = 9f;
        private const int MostCompanions = 4, MostGuards = 6;

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        internal const string KeepNight = "sotor_blood_keep_night";

        internal static void Brighten(Mission mission, string where)
        {
            try
            {
                mission?.Scene?.SetAtmosphereWithName(KeepNight);
                SotorLog.Info($"Blood Keep: {where} in the keep's night ({KeepNight}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: {where}'s night ({KeepNight}) failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                Mission.SetMissionMode(MissionMode.StartUp, true);
                Mission.IsInventoryAccessible = false;

                int hour = (int)CampaignTime.Now.CurrentHourInDay;
                if (Mode == Visit.Fight || Mode == Visit.Knighting || hour >= 19 || hour < 6) Brighten(Mission, $"the {Mode} visit");

                if (Mode != Visit.Fight) SotorVampireHouse.PaintKeepBanners(Mission.Scene, "Blood Keep");
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                Team team = Mission.Teams.Add(BattleSideEnum.Defender, c1, c2);
                Mission.PlayerTeam = team;
                switch (Mode)
                {
                    case Visit.Fight: SetUpFight(team); break;
                    case Visit.Arrival: SetUpArrival(team); break;
                    case Visit.Knighting: SetUpKnighting(team); break;
                    default: SetUpWalk(team); break;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Blood Keep: the {Mode} visit failed to start ({ex.GetType().Name}): {ex.Message}");
            }
            try { PlaceWaysOut(); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the ways out failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        public override void OnAgentPanicked(Agent affectedAgent)
        {
            base.OnAgentPanicked(affectedAgent);
            try
            {
                if (affectedAgent?.Character == null) return;
                if (!affectedAgent.IsHero && affectedAgent != _halder && affectedAgent != _halderFoe) return;
                Vec3 p = affectedAgent.Position;
                SotorLog.Info($"Blood Keep: {affectedAgent.Name} ({affectedAgent.Character.StringId}) PANICKED at morale {affectedAgent.GetMorale():0.0}, "
                              + $"at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}), the {Mode} visit, {Phase}.");
            }
            catch { }
        }

        private static readonly (string Name, Vec3 StandAt, Vec2 Toward, float Width, float Height)[] WaysOut =
        {
            ("the hall's door", new Vec3(24.7f, 60.68f, 21.5f), new Vec2(-1f, 0f), 2.0f, 3.2f),
            ("the keep's gate", new Vec3(55.05f, 51.61f, 0.01f), new Vec2(0f, -1f), 3.6f, 4.5f),
        };
        private readonly List<SotorArenaExitDoor> _waysOut = new List<SotorArenaExitDoor>();
        private float _noLeaveSaidAt = -10f;

        private bool CanLeave
        {
            get
            {
                if (Mode == Visit.Fight) return Phase == Beat.Lost || _player == null || !_player.IsActive();
                if (Mode == Visit.Knighting) return SotorBloodKeep.CeremonyOver;

                if (_player == null || !_player.IsActive() || _kfDeadAt >= 0f) return true;
                if (_reckon != Reckon.None || _rebel != Rebel.None) return false;
                return true;
            }
        }

        private void PlaceWaysOut()
        {
            var made = new List<string>();
            foreach (var way in WaysOut)
            {
                SotorArenaExitDoor door = SotorArenaExitDoor.PlaceFacing(Mission.Scene, way.Name, way.StandAt, way.Toward, way.Width, way.Height,
                    "sotor_vp2_bk_door_leave", out string how);
                if (door == null) continue;
                string name = way.Name;
                Mission mission = Mission;
                door.Open = CanLeave;
                door.OnLeave = () => SotorNextFrame.Run(() =>
                {
                    try { if (Mission.Current == mission && mission != null && !mission.MissionEnded) Leave("by " + name); }
                    catch (Exception ex) { SotorLog.Warn($"Blood Keep: leaving by {name} failed ({ex.GetType().Name}): {ex.Message}"); }
                });
                _waysOut.Add(door);
                made.Add($"{name} ({how})");
            }
            SotorLog.Info($"Blood Keep: {_waysOut.Count} of {WaysOut.Length} ways out: {string.Join("; ", made)}; open now: {CanLeave}.");
        }

        private void TickWaysOut()
        {
            if (_waysOut.Count == 0) return;
            bool open = CanLeave;
            foreach (SotorArenaExitDoor door in _waysOut) door.Open = open;
        }

        public override InquiryData OnEndMissionRequest(out bool canLeave)
        {
            canLeave = CanLeave;
            if (!canLeave && Mission.CurrentTime - _noLeaveSaidAt > 3f)
            {
                _noLeaveSaidAt = Mission.CurrentTime;
                InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered(
                    Mode == Visit.Knighting ? "sotor_vp2_house_no_leave" : "sotor_vp2_bk_no_leave")));
                SotorLog.Info($"Blood Keep: Tab refused (the {Mode} visit, {Phase}).");
            }
            return null;
        }

        private Agent SpawnPlayer(Team team, Vec3 at, Vec2 face, bool armed)
        {
            _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                .Team(team)
                .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(Norm(face))
                .NoHorses(true)
                .CivilianEquipment(!armed)
                .Controller(AgentControllerType.Player));
            _player.FadeIn();
            return _player;
        }

        private Agent Spawn(CharacterObject who, Vec3 at, Vec2 face, Team team, bool civilian, Formation formation = null, Equipment outfit = null)
        {
            if (who == null) return null;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(Norm(face))
                .NoHorses(true)
                .CivilianEquipment(civilian)
                .Controller(AgentControllerType.AI);
            if (formation != null) build.Formation(formation);

            if (outfit != null) build.Equipment(outfit);

            if (!who.IsHero && who.StringId == SotorVampireHouse.RowanId) build.BodyProperties(SotorVampireHouse.RowanBody(who));
            else if (!who.IsHero && who.StringId == SotorVampireHouse.CountessId) build.BodyProperties(SotorVampireHouse.CountessBody(who));

            if (!civilian && who.StringId == CampaignBehaviors.SotorMentorHeroes.CountessId && CountessBareheaded)
            {
                Equipment bare = who.FirstBattleEquipment?.Clone();
                if (bare != null)
                {
                    if (!_rearming)
                        for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                            bare[s] = default(EquipmentElement);
                    build.Equipment(bare);
                }
            }
            Agent agent = Mission.SpawnAgent(build);
            agent.FadeIn();
            return agent;
        }

        private static CharacterObject Character(string id) => SotorGravemootPreview.Character(id);

        private bool CountessBareheaded => Mode != Visit.Fight || _staging || _staged;

        private bool _rearming;

        private static CharacterObject HalderCharacter() => CampaignBehaviors.SotorMentorHeroes.Halder()?.CharacterObject ?? Character(HalderId);

        private static Vec2 Norm(Vec2 v) => v.LengthSquared > 0.0001f ? v.Normalized() : Vec2.Forward;

        private static Vec2 Toward(Vec3 from, Vec3 to) => Norm(to.AsVec2 - from.AsVec2);

        private void NoTalk(Agent a)
        {
            if (a == null) return;
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk != null) Uninteractable(talk).Add(a);
        }

        private void Talk(Agent with, string what)
        {
            try
            {
                if (with == null || !with.IsActive()) return;
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(with, false);
                SotorLog.Info($"Blood Keep: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private static readonly (string Id, int Count)[] HallHunters =
        {
            ("sotor_wh_inquisitor", 3), ("sotor_wh_warrior_priest", 6), ("sotor_wh_templar", 6),
            ("sotor_wh_retinue_headhunter", 6), ("sotor_wh_retinue_hunter", 4), ("sotor_wh_flagellant", 4), ("sotor_wh_zealot", 3),
        };

        private static readonly (Vec3 At, Vec2 Facing, (string Id, int Count)[] Men)[] WayUpGuards =
        {

            (new Vec3(55.4f, 66.0f, 0.2f), new Vec2(0f, -1f), new[] { ("sotor_wh_zealot", 4), ("sotor_wh_flagellant", 2), ("sotor_wh_retinue_hunter", 2) }),

            (new Vec3(54.5f, 76.0f, 0.3f), new Vec2(0f, -1f), new[] { ("sotor_wh_templar", 3), ("sotor_wh_retinue", 3) }),

            (new Vec3(39.5f, 78.0f, 12.5f), new Vec2(1f, 0f), new[] { ("sotor_wh_warrior_priest", 1), ("sotor_wh_zealot", 3), ("sotor_wh_retinue_headhunter", 2) }),
        };

        private bool InHall(Vec3 p) => p.z > 20.5f && p.x < 37.6f && p.AsVec2.Distance(HalderSpot.AsVec2) < 14f;

        private Team _guardsTeam, _hallTeam;
        private SotorElderFury _elderFury;
        private readonly List<Agent> _guards2 = new List<Agent>();
        private readonly HashSet<Agent> _downed = new HashSet<Agent>();

        private Team HuntersTeam(bool atPeace)
        {
            Team t = Mission.Teams.Add(BattleSideEnum.Attacker, 0xFFB8B8B8u, 0xFF2B1414u, CampaignBehaviors.SotorHunterHideout.HammerClan?.Banner, true, false, true);
            if (atPeace)
            {
                t.SetIsEnemyOf(Mission.PlayerTeam, false);
                Mission.PlayerTeam.SetIsEnemyOf(t, false);
            }
            return t;
        }

        private List<CharacterObject> Troops((string Id, int Count)[] men)
        {
            var list = new List<CharacterObject>();
            foreach (var (id, count) in men)
            {
                CharacterObject troop = Character(id);
                if (troop == null) { SotorLog.Warn($"Blood Keep: no hunter troop {id}."); continue; }
                for (int i = 0; i < count; i++) list.Add(troop);
            }
            return list;
        }

        private void SetUpFight(Team team)
        {

            Mission.SetMissionMode(MissionMode.Battle, true);
            Mission.IsFriendlyMission = false;
            Vec2 toHalder = FightFacing;
            SpawnPlayer(team, FightPlayer, toHalder, true);
            Formation ours = team.GetFormation(FormationClass.Infantry);
            _player.Formation = ours;
            Hero rowanHero = SotorBloodKeep.RowanJoined ? SotorBloodKeep.RowanHero : null;

            var crew = new List<CharacterObject>();
            if (_crew != null)
                foreach (var (who, count) in _crew)
                    for (int i = 0; i < count; i++) crew.Add(who);
            else
                crew.AddRange(MobileParty.MainParty?.MemberRoster?.GetTroopRoster()
                    .Where(e => e.Character != null && e.Character.IsHero && !e.Character.IsPlayerCharacter && e.Character.HeroObject != null
                                && !e.Character.HeroObject.IsWounded && e.Character.HeroObject != rowanHero)
                    .Select(e => e.Character).Take(MostCompanions) ?? Enumerable.Empty<CharacterObject>());
            _crew = null;

            List<Vec3> spots = SpotsAround(CrewMuster, toHalder, crew.Count + 4);
            int spot = 0;
            Vec3 NextSpot() => spot < spots.Count ? spots[spot++] : CrewMuster;

            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Countess();
            _elder = SpawnWhole(Character(CampaignBehaviors.SotorMentorDialogs.VampireId), NextSpot(), toHalder, team, ours);
            _elderFury = SotorElderFury.Empower(_elder, "the Arch Lector's fight");
            _countess = SpawnWhole(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), NextSpot(), toHalder, team, ours);
            if (_countess != null) ArmCountess(_countess);

            if (SotorBloodKeep.RowanJoined && rowanHero?.CharacterObject != null)
            {
                SotorVampireHouse.FullHealth(rowanHero);
                _rowan = SpawnWhole(rowanHero.CharacterObject, NextSpot(), toHalder, team, ours);
            }
            else if (SotorBloodKeep.RowanJoined) SotorLog.Warn("Blood Keep: Rowan joined but his hero was not found; he is not placed.");
            foreach (Agent a in new[] { _elder, _countess, _rowan }) if (a != null) NoTalk(a);

            foreach (CharacterObject c in crew)
            {
                Vec3 at = NextSpot();
                Agent a = Spawn(c, at, toHalder, team, false, ours);
                if (a == null) continue;
                _allies.Add(a);
                NoTalk(a);
            }

            _guardsTeam = HuntersTeam(false);
            FormationClass[] posts = { FormationClass.Infantry, FormationClass.Ranged, FormationClass.Cavalry };
            var placed = new List<string>();
            for (int p = 0; p < WayUpGuards.Length; p++)
            {
                var (at, facing, men) = WayUpGuards[p];
                List<CharacterObject> troops = Troops(men);
                List<Vec3> where = SpotsAround(at, facing, troops.Count);
                int n = Math.Min(troops.Count, where.Count);
                Formation post = _guardsTeam.GetFormation(posts[p % posts.Length]);
                post.BeginSpawn(n, false);
                for (int i = 0; i < n; i++)
                {
                    Agent g = Spawn(troops[i], where[i], facing, _guardsTeam, false, post);
                    if (g == null) continue;
                    g.SetWatchState(Agent.WatchState.Alarmed);
                    _guards2.Add(g);
                }
                post.EndSpawn();
                post.SetMovementOrder(MovementOrder.MovementOrderStop);
                post.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                placed.Add($"{n} of {troops.Count} at ({at.x:0}, {at.y:0}, {at.z:0})");
            }

            _hallTeam = HuntersTeam(true);
            Vec2 toYou = HalderFacing;
            _halder = Spawn(HalderCharacter(), HalderSpot, toYou, _hallTeam, false);
            List<CharacterObject> band = Troops(HallHunters);
            List<Vec3> theirs = SpotsAround(BandMuster, toYou, band.Count * 2 + 8);

            theirs.RemoveAll(p =>
            {
                Vec2 d = p.AsVec2 - HalderSpot.AsVec2;
                float ahead = d.x * toYou.x + d.y * toYou.y, across = Math.Abs(d.x * -toYou.y + d.y * toYou.x);
                return d.LengthSquared < 0.8f || (ahead > -0.6f && across < 1.5f);
            });
            if (theirs.Count > band.Count) theirs.RemoveRange(band.Count, theirs.Count - band.Count);
            for (int i = 0; i < band.Count && i < theirs.Count; i++)
            {
                Agent a = Spawn(band[i], theirs[i], toYou, _hallTeam, false);
                if (a == null) continue;
                _foes.Add(a);
                NoTalk(a);
            }

            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            foreach (Agent a in _allies.Concat(new[] { _elder, _countess, _rowan, _player }))
                if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            CrewOrders(true);
            Phase = Beat.Approach;
            SotorLog.Info($"Blood Keep: the Arch Lector's fight is set: {_allies.Count} of your crew, the Elder {(_elder != null ? "in" : "MISSING")}, "
                          + $"the Countess {(_countess != null ? "in" : "MISSING")}, Rowan {(_rowan != null ? "in" : SotorBloodKeep.RowanJoined ? "MISSING" : "not with you")}; "
                          + $"{_guards2.Count} guards on the way up ({string.Join("; ", placed)}); "
                          + $"Halder {(_halder == null ? "MISSING" : "")} with {_foes.Count} hunters in the hall ({spots.Count} spots for yours, {theirs.Count} for his).");
        }

        private bool _crewCharging;

        private void CrewOrders(bool force)
        {
            Formation ours = Mission.PlayerTeam?.GetFormation(FormationClass.Infantry);
            if (ours == null) return;
            bool guards = _guards2.Any(g => g != null && g.IsActive());
            if (!force && guards == _crewCharging) return;
            _crewCharging = guards;
            try
            {
                ours.SetMovementOrder(guards ? MovementOrder.MovementOrderCharge : MovementOrder.MovementOrderFollow(_player));
                SotorLog.Info($"Blood Keep: your crew {(guards ? "charges the guards on the way up" : "follows you up")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the crew's order failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Agent SpawnWhole(CharacterObject who, Vec3 at, Vec2 face, Team team, Formation formation)
        {
            if (who == null) return null;
            if (who.IsHero && who.HeroObject != null) SotorVampireHouse.FullHealth(who.HeroObject);
            Agent a = Spawn(who, at, face, team, false, formation);
            if (a != null) a.Health = a.HealthLimit;
            return a;
        }

        internal static void ArmCountess(Agent countess)
        {
            try
            {
                var extra = new List<string> { SotorNecromanticChampionHelper.AbilityId };
                if (SotorBloodKeep.HalderBeaten)
                    foreach (var template in AbilityFactory.GetTemplatesByLore(SotorLores.DarkMagic))
                        if (template?.StringID != null && template.StringID != CountessNoSpell && !extra.Contains(template.StringID)) extra.Add(template.StringID);
                bool casts = SotorApprenticeCaster.EquipSchool(countess, SotorLores.LoreOfNecromancy, SpellCastingLevel.Master,
                    extra, SotorBloodKeepSiegeController.CountessWinds);
                if (!casts) return;
                SotorLog.Info($"Blood Keep: the Countess armed: Necromancy at Master, {extra.Count - 1} Dark Magic spells{(extra.Count > 1 ? " (no Doom Bolt)" : ", the keep not yet taken")}.");
                SotorDuelWizardAIComponent.FightLikeTheLich(countess, 2f);
                SotorNecromanticChampionHelper.SetPiecesFor(countess, SotorRogueNecromancer.MarshalPieces);
                Hero hero = countess.GetHero();
                if (hero != null && hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the Countess's magic failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string CountessNoSpell = "DoomBolt";

        internal static void ArmCountessWithYou(Agent countess)
        {
            try
            {
                var extra = new List<string> { SotorNecromanticChampionHelper.AbilityId };

                foreach (var template in AbilityFactory.GetTemplatesByLore(SotorLores.DarkMagic))
                    if (template?.StringID != null && template.StringID != CountessNoSpell && !extra.Contains(template.StringID)) extra.Add(template.StringID);
                Hero hero = countess.GetHero();
                float pool = hero != null && hero.GetExtendedInfo() != null ? hero.GetMaxWindsOfMagic() : 0f;
                bool casts = SotorApprenticeCaster.EquipSchool(countess, SotorLores.LoreOfNecromancy, SpellCastingLevel.Archmage, extra, pool);
                if (!casts) return;
                SotorDuelWizardAIComponent.FightLikeTheLich(countess, 2f);
                SotorNecromanticChampionHelper.SetPiecesFor(countess, SotorRogueNecromancer.MarshalPieces);
                if (hero != null && hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
                SotorLog.Info($"The Countess rides with you: Necromancy at Archmage, {extra.Count - 1} Dark Magic spells, her Marshal; {pool:0} Winds.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"The Countess's magic (with you) failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private List<Vec3> SpotsAround(Vec3 center, Vec2 facing, int count, float spacing = 1.3f)
        {
            var list = new List<Vec3>();
            Vec2 side = new Vec2(-facing.y, facing.x);
            for (int ring = 0; ring <= 14 && list.Count < count; ring++)
                for (int j = -ring; j <= ring && list.Count < count; j++)
                    for (int i = -ring; i <= ring && list.Count < count; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                        Vec2 d = side * (i * spacing) - facing * (j * spacing);
                        Vec3 probe = new Vec3(center.x + d.x, center.y + d.y, center.z + 0.6f);
                        Vec3 ground = new WorldPosition(Mission.Scene, UIntPtr.Zero, probe, false).GetGroundVec3();
                        if (!ground.IsValid || Math.Abs(ground.z - center.z) > 1.5f || !OnFace(ground)) continue;
                        if (list.Any(p => p.DistanceSquared(ground) < spacing * spacing * 0.8f)) continue;
                        list.Add(ground);
                    }
            return list;
        }

        private bool OnFace(Vec3 p)
        {
            PathFaceRecord record = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref record, p, true);
            return record.IsValid();
        }

        private bool IsSideHero(Agent a) => a != null && (a == _elder || a == _countess || a == _rowan);

        private readonly Dictionary<Agent, float> _knockedOut = new Dictionary<Agent, float>();
        private const float KnockedOutFor = 2.6f;

        private void StepOut(Agent a)
        {
            if (!_downed.Add(a)) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Invulnerable);
                a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                a.Formation = null;
                PlayAct(a, "act_death_fall_back_heavy");
                _knockedOut[a] = 0f;
                SotorLog.Info($"Blood Keep: {a.Name} is knocked out.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: {a.Name} could not be knocked out ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickDowned(float dt)
        {
            if (_stepOut.Count > 0)
            {
                foreach (Agent a in _stepOut.ToList()) if (a != null && a.IsActive()) StepOut(a);
                _stepOut.Clear();
            }
            if (_knockedOut.Count == 0) return;
            foreach (Agent a in _knockedOut.Keys.ToList())
            {
                float t = _knockedOut[a] + dt;
                _knockedOut[a] = t;
                if (t < KnockedOutFor) continue;
                _knockedOut.Remove(a);
                try { if (a.IsActive()) a.FadeOut(false, false); } catch { }
            }
        }

        private void MakeWholeAgain()
        {
            foreach (Agent a in new[] { _elder, _countess, _rowan })
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    if (_downed.Contains(a)) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    a.Health = a.HealthLimit;
                }
                catch { }
            }
            _downed.Clear();
        }

        private void StartFight()
        {
            Phase = Beat.Fighting;
            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;

            Team theirs = _hallTeam ?? Mission.Teams.Attacker;
            if (theirs != null && theirs != Mission.PlayerTeam)
            {
                theirs.SetIsEnemyOf(Mission.PlayerTeam, true);
                Mission.PlayerTeam.SetIsEnemyOf(theirs, true);
            }
            Formation formation = theirs?.GetFormation(FormationClass.Infantry);
            _halderFoe = _halder != null && _halder.IsActive() ? _halder : null;
            _halder = null;
            foreach (Agent a in _foes.Concat(new[] { _halderFoe }))
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    if (formation != null && a.Formation != formation) a.Formation = formation;
                    a.SetWatchState(Agent.WatchState.Alarmed);
                }
                catch { }
            }
            _foes.RemoveAll(a => a == null || !a.IsActive());
            if (formation != null)
            {
                formation.SetMovementOrder(MovementOrder.MovementOrderCharge);
                formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
            }

            if (_halderFoe != null)
            {
                float hp = _halderFoe.HealthLimit * HalderHealthFactor;
                _halderFoe.BaseHealthLimit = hp;
                _halderFoe.HealthLimit = hp;
                _halderFoe.Health = hp;
                _halderFoe.SetMortalityState(Agent.MortalityState.Mortal);
                _halderFoe.UpdateAgentProperties();
            }
            Formation ours = Mission.PlayerTeam.GetFormation(FormationClass.Infantry);
            ours?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            foreach (Agent a in _allies.Concat(new[] { _elder, _countess, _rowan }))
                if (a != null && a.IsActive()) a.SetWatchState(Agent.WatchState.Alarmed);
            SotorLog.Info($"Blood Keep: the Arch Lector's fight is on (his health {_halderFoe?.HealthLimit ?? 0:0}, {_foes.Count} hunters).");
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (affectedAgent == null) return;

            if (_rebel != Rebel.None) { RebelHit(affectedAgent); return; }
            if (_reckon != Reckon.None) { ReckonHit(affectedAgent); return; }
            if (Mode != Visit.Fight) return;

            if (IsSideHero(affectedAgent))
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                if (affectedAgent.Health <= 1.5f) _stepOut.Add(affectedAgent);
                return;
            }
            if (Phase != Beat.Fighting || affectedAgent != _halderFoe) return;

            if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
            if (affectedAgent.Health > Math.Max(1.5f, affectedAgent.HealthLimit * HalderYieldsAt)) return;

            _yieldAsked = true;
        }

        private bool _yieldAsked;
        private readonly List<Agent> _stepOut = new List<Agent>();

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);

            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);

            bool fell = agentState == AgentState.Killed || agentState == AgentState.Unconscious;

            if (fell) RkHalderRemoved(affectedAgent);

            if (fell) RbHalderRemoved(affectedAgent);

            if (fell && affectedAgent != null && affectedAgent == _player && (_reckon != Reckon.None || _rebel != Rebel.None)) { Try("your fall in the king's answer", KfYouFell); return; }
            if (Mode != Visit.Fight || affectedAgent == null) return;

            bool fighting = Phase == Beat.Fighting || Phase == Beat.Approach || Phase == Beat.PreTalk;
            if (fighting && affectedAgent == _player) Try("the lost fight", Lose);
            else if (Phase == Beat.Fighting && affectedAgent == _halderFoe)
            {

                _halderFoe = null;
                _halderChoice = 1;
                Try("Halder's end", () => { Yield(); });
            }
        }

        private float _beatTimer;

        private Agent _halderDown;
        private bool _staged;
        private const float StageAfter = 2.2f, TalkAfterStage = 1.0f;
        private static ActionIndexCache _wearyStart, _wearyLoop;
        private static bool _wearyMade;

        private void Yield()
        {
            if (Phase != Beat.Fighting) return;
            Phase = Beat.Yielded;
            _beatTimer = 0f;
            _staged = false;
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            foreach (Team t in new[] { _hallTeam, _guardsTeam })
                if (t != null) try { t.SetIsEnemyOf(Mission.PlayerTeam, false); Mission.PlayerTeam.SetIsEnemyOf(t, false); } catch { }
            Mission.PlayerTeam.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
            foreach (Agent a in _allies) if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Patrolling); } catch { }
            try { _player?.SetWatchState(Agent.WatchState.Patrolling); } catch { }

            if (_halderFoe != null && _halderFoe.IsActive())
            {
                _halderFoe.SetMortalityState(Agent.MortalityState.Invulnerable);
                if (_halderFoe.Health < 1f) _halderFoe.Health = 1f;
                PlayAct(_halderFoe, "act_death_fall_back_heavy");
                _halderDown = _halderFoe;
            }
            _halderFoe = null;

            MakeWholeAgain();
            _stepOut.Clear();
            SotorLog.Info($"Blood Keep: the Arch Lector is knocked out{(_halderDown == null ? " (missing)" : "")}; the fight stops.");
        }

        private static readonly Vec3 FatePlayer = new Vec3(28.6f, 67.0f, 21.50f);
        private static readonly Vec3 FateElder = new Vec3(26.9f, 65.5f, 21.56f);
        private static readonly Vec3 FateCountess = new Vec3(26.9f, 68.5f, 21.48f);
        private static readonly Vec3 FateRowan = new Vec3(28.3f, 69.0f, 21.48f);

        private static readonly Vec3 FateHalder = new Vec3(27.6f, 69.8f, 21.48f);
        private bool _staging;

        private void StageHisFate()
        {
            _staged = true;
            KfClearEffects();

            bool died = _halderDown == null && _halderChoice == 1;
            CharacterObject who = _halderDown?.Character as CharacterObject ?? HalderCharacter();
            int gone = 0;
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || a == _player) continue;
                if (a.IsMount && a.RiderAgent == _player) continue;
                try { a.FadeOut(true, false); gone++; } catch { }
            }
            Try("clearing the bodies", () => Mission.ClearCorpses(false));
            Try("clearing the missiles", () => Mission.ClearMissiles());
            _foes.Clear();
            _guards2.Clear();
            _allies.Clear();
            _downed.Clear();
            _stepOut.Clear();
            _knockedOut.Clear();
            _halderDown = null;
            _elder = _countess = _rowan = null;
            Team team = Mission.PlayerTeam;
            if (_player != null && _player.IsActive())
            {
                Try("you to the throne room", () =>
                {
                    _player.TeleportToPosition(FatePlayer);
                    Vec2 d = Toward(FatePlayer, HalderSpot);
                    _player.LookDirection = new Vec3(d.x, d.y, 0f);
                    _player.SetMovementDirection(in d);
                });
            }

            if (!died)
            {
                _halder = Spawn(who, HalderSpot, HalderFacing, team, false);
                if (_halder != null)
                {
                    _halder.SetMortalityState(Agent.MortalityState.Invulnerable);
                    _halder.Health = Math.Max(1f, _halder.HealthLimit * 0.1f);
                    try { _halder.SetAgentFlags(_halder.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                    PlayWeary(_halder, true);
                }
            }

            _elder = SpawnWhole(Character(CampaignBehaviors.SotorMentorDialogs.VampireId), FateElder, Toward(FateElder, HalderSpot), team, null);
            _countess = SpawnWhole(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), FateCountess, Toward(FateCountess, HalderSpot), team, null);
            PlaceRowan(team, FateRowan, Toward(FateRowan, HalderSpot));
            foreach (Agent a in new[] { _elder, _countess, _rowan })
                if (a != null) try { a.SetWatchState(Agent.WatchState.Patrolling); } catch { }
            NoTalk(_countess);
            NoTalk(_rowan);
            SotorLog.Info($"Blood Keep: his fate is staged in the throne room: {gone} left the hall, the bodies cleared; Halder "
                          + $"{(died ? "dead" : _halder == null ? "MISSING" : "stands holding his side")}, the Elder {(_elder != null ? "and" : "MISSING,")} "
                          + $"the Countess {(_countess != null ? "beside him" : "MISSING")}{(_rowan != null ? ", Rowan by you" : "")}.");
        }

        private static Vec3 Off(Vec2 fwd, Vec2 side, float along, float across) =>
            new Vec3(fwd.x * along + side.x * across, fwd.y * along + side.y * across, 0f);

        private Vec3 FirstSpot(Vec3 near, Vec2 facing)
        {
            List<Vec3> s = SpotsAround(near, facing, 1);
            return s.Count > 0 ? s[0] : near;
        }

        private void Place(Agent a, Vec3 to, Vec3 look)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                Vec3 p = FirstSpot(to, Toward(to, look));
                a.Formation = null;
                a.TeleportToPosition(p);
                Vec2 d = Toward(p, look);
                a.LookDirection = new Vec3(d.x, d.y, 0f);
                a.SetMovementDirection(in d);
                a.SetWatchState(Agent.WatchState.Patrolling);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: {a.Name} could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void PlayAct(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try { agent.SetActionChannel(0, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {action} could not be played ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static void PlayWeary(Agent agent, bool start)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {

                if (!_wearyMade) { _wearyStart = ActionIndexCache.Create("act_conversation_weary_start"); _wearyLoop = ActionIndexCache.Create("act_conversation_weary_loop"); _wearyMade = true; }
                ActionIndexCache now = agent.GetCurrentAction(0);
                if (!start && (now == _wearyStart || now == _wearyLoop)) return;
                agent.SetActionChannel(0, start ? _wearyStart : _wearyLoop, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch
            {

            }
        }

        private void Lose()
        {
            if (Phase == Beat.Lost) return;
            Phase = Beat.Lost;
            _beatTimer = 0f;
            SotorBloodKeep.OnHalderWon();
        }

        private void TickFight(float dt)
        {
            _beatTimer += dt;
            switch (Phase)
            {
                case Beat.Approach:

                    TickDowned(dt);

                    if (_fightAsked && !Talking)
                    {
                        _fightAsked = false;
                        StartFight();
                        return;
                    }
                    if (Talking || _player == null || !_player.IsActive()) return;
                    CrewOrders(false);
                    if (_halder == null)
                    {
                        if (_beatTimer > 2f) StartFight();
                        return;
                    }

                    if (!InHall(_player.Position)) return;
                    Phase = Beat.PreTalk;
                    SotorLog.Info($"Blood Keep: you step into the hall ({_guards2.Count(g => g != null && g.IsActive())} guards still on the way up).");
                    Talk(_halder, "the Arch Lector's words");
                    return;
                case Beat.PreTalk:
                    if (Talking) return;

                    _fightAsked = false;
                    StartFight();
                    return;
                case Beat.Fighting:
                    TickDowned(dt);

                    if (_yieldAsked || (_halderFoe != null && _halderFoe.IsActive() && _halderFoe.Health <= _halderFoe.HealthLimit * HalderYieldsAt))
                    {
                        _yieldAsked = false;
                        Yield();
                        return;
                    }

                    if (_halderFoe == null && !_foes.Any(a => a != null && a.IsActive())) Yield();
                    return;
                case Beat.Yielded:

                    if (_fade != 0) return;
                    if (!_staged)
                    {
                        if (_beatTimer < StageAfter || _staging) return;
                        _staging = true;
                        FadeThrough(StageHisFate, () => { _beatTimer = 0f; });
                        return;
                    }
                    PlayWeary(_halder, false);

                    if (Talking)
                    {
                        bool withHalder = _halder != null && Campaign.Current?.ConversationManager?.ConversationAgents?.Any(a => (object)a == _halder) == true;
                        if (withHalder) Phase = Beat.HalderTalk;
                        return;
                    }
                    if (_beatTimer < TalkAfterStage) return;
                    if (_halder == null)
                    {

                        if (_halderChoice == 0) _halderChoice = 1;
                        CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
                        SotorBloodKeep.OnHalderBeaten();
                        Phase = Beat.AfterHalder;
                        _beatTimer = 0f;
                        return;
                    }
                    Phase = Beat.HalderTalk;
                    Talk(_halder, "the Arch Lector's last words");
                    return;
                case Beat.HalderTalk:
                    if (Talking)
                    {
                        PlayWeary(_halder, false);
                        return;
                    }
                    if (_halderChoice == 0) _halderChoice = 1;
                    if (_halderChoice == 2) SotorBloodPath.SetFlag(SotorBloodPath.KHalderTurned);
                    SotorBloodKeep.OnHalderBeaten();
                    Phase = Beat.AfterHalder;
                    _beatTimer = 0f;
                    if (_halderChoice == 1 && _halder != null && _halder.IsActive())
                        FadeThrough(Execute, () => { _beatTimer = 0f; });
                    else if (_halderChoice == 2 && _halder != null && _halder.IsActive() && _countess != null && _countess.IsActive())
                    {

                        Vec3 by = _countess.Position + new Vec3(FightHallSide.x * 1.2f, FightHallSide.y * 1.2f, 0f);
                        WalkTo(_halder, by);
                    }
                    return;
                case Beat.AfterHalder:
                    if (_fade != 0 || _beatTimer < 1.2f || Talking) return;
                    Phase = Beat.ElderTalk;
                    Talk(_elder, "the Elder's words in the hall");
                    return;
                case Beat.ElderTalk:
                    if (Talking) return;

                    Phase = Beat.Leaving;
                    _beatTimer = 0f;
                    _followAsked = false;
                    return;
                case Beat.Leaving:
                    if (_beatTimer < 0.8f) return;
                    Phase = Beat.None;

                    SotorBloodKeep.OpenAfterThisMission(() => Open(Visit.Arrival));
                    Leave("to the clean keep");
                    return;
                case Beat.Lost:
                    if (_beatTimer < 3f) return;
                    Phase = Beat.None;
                    Leave("the fight is lost");
                    return;
            }
        }

        private void Execute()
        {
            Agent h = _halder;
            _halder = null;
            if (h == null || !h.IsActive()) return;
            try
            {
                h.SetMortalityState(Agent.MortalityState.Mortal);
                var blow = new Blow(_player != null ? _player.Index : h.Index)
                {
                    DamageType = DamageTypes.Cut,
                    BaseMagnitude = 10000f,
                    GlobalPosition = h.Position,
                    DamagedPercentage = 1f,
                };
                h.Die(blow, Agent.KillInfo.Invalid);
                SotorLog.Info("Blood Keep: the Arch Lector executed.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the execution failed ({ex.GetType().Name}): {ex.Message}; he is taken away instead.");
                try { h.FadeOut(true, false); } catch { }
            }

            CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
        }

        private static void WalkTo(Agent agent, Vec3 to)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, to, false);
                agent.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: a walk failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void WalkToFacing(Agent agent, Vec3 to, Vec2 face)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, to, false);
                agent.SetScriptedPositionAndDirection(ref pos, face.RotationInRadians, false,
                    Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: a walk failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Vec2 GuardFacing()
        {
            StandingPoint seat = _countessSeat ?? FindNamedSeat(CountessSeatName);
            if (seat != null)
            {
                Vec2 f = seat.GameEntity.GetGlobalFrame().rotation.f.AsVec2;
                if (f.LengthSquared > 0.01f) return f.Normalized();
            }
            return CouchBesideFacing;
        }

        private void HalderGuards(Vec3 at)
        {
            if (_halder == null || !_halder.IsActive()) return;
            Vec2 face = GuardFacing();
            WalkToFacing(_halder, at, face);
            SotorLog.Info($"Blood Keep: Halder stands guard by her couch at ({at.x:0.0}, {at.y:0.0}), facing ({face.x:0.00}, {face.y:0.00}).");
        }

        private float _autoTalk = -1f;
        private Agent _autoTalkWith;
        private string _autoTalkWhat;

        private void AutoTalk(Agent with, float after, string what)
        {
            _autoTalkWith = with;
            _autoTalk = after;
            _autoTalkWhat = what;
        }

        private const bool KeepCivilian = false;

        private void SetUpArrival(Team team)
        {
            SpawnPlayer(team, HallPlayer, Toward(HallPlayer, Throne), !KeepCivilian);
            _elder = Spawn(Character(CampaignBehaviors.SotorMentorDialogs.VampireId), ElderStand, Toward(ElderStand, HallPlayer), team, KeepCivilian);

            Vec2 cFace = Toward(CountessArrival, HallPlayer);
            Vec3 cAt = SpotOr(SpCountessTalk, CountessArrival, ref cFace);
            _countess = Spawn(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), cAt, cFace, team, KeepCivilian);
            if (SotorBloodKeep.HalderTurned) _halder = Spawn(HalderCharacter(), HalderArrival, Toward(HalderArrival, HallPlayer), team, KeepCivilian);
            Vec2 rFace = Toward(RowanHall, Throne);
            Vec3 rAt = SpotOr(SpRowanSword, RowanHall, ref rFace);
            PlaceRowan(team, rAt, rFace);
            AutoTalk(_elder, 1.0f, "\"The Keep is ours\"");
        }

        internal static void AfterArrivalTalk()
        {
            var m = Current;
            if (m == null) return;
            Vec2 face = LibraryFacing;
            Vec3 lib = m.SpotOr(SpCountessLibrary, Library, ref face);
            WalkTo(m._countess, lib);
            WalkTo(m._halder, lib + new Vec3(0.9f, -0.7f, 0f));

            m._couchAfterTalk = true;
            m._talkedCountess = false;
        }

        private void SetUpWalk(Team team)
        {
            SpawnPlayer(team, HallPlayer, Toward(HallPlayer, Throne), !KeepCivilian);

            bool elderHere = !CampaignBehaviors.SotorBloodEnd.ElderGone && !YardElder;
            _throneSeat = elderHere ? FindThroneSeat() : null;
            if (!elderHere) { }
            else if (_throneSeat != null)
            {
                MatrixFrame f = _throneSeat.GameEntity.GetGlobalFrame();
                _elder = Spawn(Character(CampaignBehaviors.SotorMentorDialogs.VampireId), f.origin, f.rotation.f.AsVec2, team, KeepCivilian);
                Seat(_elder, _throneSeat);
            }
            else _elder = Spawn(Character(CampaignBehaviors.SotorMentorDialogs.VampireId), ElderStand, Toward(ElderStand, HallPlayer), team, KeepCivilian);

            Hero countessHero = CampaignBehaviors.SotorMentorHeroes.Countess(false);
            Hero halderYours = CampaignBehaviors.SotorMentorHeroes.Halder(false);
            bool countessPuppet = countessHero != null && countessHero.IsAlive
                                  && (SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 3 || CampaignBehaviors.SotorBloodEnd.IsYours(countessHero)
                                      || CampaignBehaviors.SotorBloodEnd.WasBound(countessHero));

            bool halderPuppet = halderYours != null && halderYours.IsAlive
                                && (CampaignBehaviors.SotorBloodEnd.IsYours(halderYours) || CampaignBehaviors.SotorBloodEnd.WasBound(halderYours));
            if (!CampaignBehaviors.SotorBloodEnd.CountessGone || countessPuppet)
            {

                _countessSeat = FindNamedSeat(CountessSeatName);
                if (_countessSeat != null)
                {
                    MatrixFrame f = _countessSeat.GameEntity.GetGlobalFrame();
                    _countess = Spawn(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), f.origin, f.rotation.f.AsVec2, team, KeepCivilian);
                    Seat(_countess, _countessSeat);
                    _countessOnCouch = true;
                }
                else _countess = Spawn(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), Library, LibraryFacing, team, KeepCivilian);

                Hero halderHero = CampaignBehaviors.SotorMentorHeroes.Halder(false);
                if ((SotorBloodKeep.HalderTurned && halderHero?.IsAlive != false && SotorBloodPath.Get(CampaignBehaviors.SotorBloodEnd.KHalderEnd) == 0
                     && !CampaignBehaviors.SotorBloodEnd.IsYours(halderHero)) || halderPuppet)
                {
                    _halder = _countessOnCouch
                        ? Spawn(HalderCharacter(), CouchBeside, GuardFacing(), team, KeepCivilian)
                        : Spawn(HalderCharacter(), LibraryBeside, LibraryFacing, team, KeepCivilian);
                    if (_countessOnCouch) HalderGuards(CouchBeside);
                }
            }

            else if (halderPuppet && _halder == null)
                _halder = Spawn(HalderCharacter(), LibraryBeside, LibraryFacing, team, KeepCivilian);
            SotorLog.Info($"Blood Keep: the walk: the Countess {(_countess != null ? (countessPuppet ? "here, your puppet" : "here") : "not here")}, "
                          + $"Halder {(_halder != null ? (halderPuppet ? "here, your puppet" : "here") : "not here")}.");

            Vec2 rFace = new Vec2(-1f, 0f);
            Vec3 spawner = SpotOr(SpRowanSpar, RowanYard, ref rFace);
            Vec2 yardForward = rFace;
            List<GameEntity> dummies = DummiesNear(spawner);
            _rowanHome = spawner;
            if (dummies.Count > 0)
            {
                rFace = SotorDummyPractice.YardFacing(dummies, spawner);
                _rowanHome = SotorDummyPractice.PracticeSpot(dummies[0].GlobalPosition, rFace, spawner.z, RowanReach());
            }
            _rowanFace = rFace;
            if (dummies.Count > 0)
            {
                _rowanPractice.Dummy = dummies[0].GlobalPosition;
                _rowanPractice.Target = DummyBody(dummies[0]);
            }
            PlaceRowan(team, _rowanHome, rFace);

            PlaceYard(team, spawner, dummies, yardForward);

            _smith = PlaceSmith(team) ?? PlaceNotableAt(SotorBloodKeep.Smith, SpSmith, SmithSpot, SmithFacing, team);
            _merchant = PlaceNotableAt(SotorBloodKeep.Merchant, SpMerchant, MerchantSpot, MerchantFacing, team);
            _steward = PlaceNotableAt(SotorBloodKeep.Steward, SpSteward, StewardSpot, HallAxis, team);
            PlaceGuards(team);
            SotorLog.Info($"Blood Keep: the walk: the Elder {(_throneSeat != null ? "on the throne" : "before the throne")}, the Countess {(_countessOnCouch ? "on her couch" : "in the library (no seat_countess)")}"
                          + $"{(_halder != null ? ", Halder beside her" : "")}{(_rowan != null ? ", Rowan" : "")}, {(_smith != null ? 1 : 0) + (_merchant != null ? 1 : 0) + (_steward != null ? 1 : 0)} tradesmen, {_guards.Count} guards.");
        }

        private Vec3 _rowanHome = RowanYard;
        private bool _rowanHomeAfterTalk;

        private bool _sparring;

        internal void RowanToSpar()
        {
            _rowanPractice.Stop("the spar");
            _sparring = true;
            _rowan = null;
        }

        internal void RowanAfterSpar(Vec3 at)
        {
            _sparring = false;
            _rowanPractice.Faced = false;
            Vec3 look = Agent.Main != null ? Agent.Main.Position : _rowanHome;
            PlaceRowan(Mission.PlayerTeam, at, Toward(at, look));
            if (_rowan == null) return;
            NoTalkOff(_rowan);
            _rowanHomeAfterTalk = true;
            AutoTalk(_rowan, 0.6f, "Rowan after the spar");
        }

        private void NoTalkOff(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Remove(a);
        }

        private const float BringFrom = 3f, BringAside = 1.3f, BringAhead = -1.0f;

        private Vec3 CountessByThrone(out Vec2 face)
        {
            Vec2 stewardFace = HallAxis;
            Vec3 s = SpotOr(SpSteward, StewardSpot, ref stewardFace);
            Vec2 rel = s.AsVec2 - Throne.AsVec2;
            float along = rel.x * HallAxis.x + rel.y * HallAxis.y, across = rel.x * HallSide.x + rel.y * HallSide.y;
            float fAlong = stewardFace.x * HallAxis.x + stewardFace.y * HallAxis.y, fAcross = stewardFace.x * HallSide.x + stewardFace.y * HallSide.y;
            face = Norm(HallAxis * fAlong - HallSide * fAcross);
            Vec2 at = Throne.AsVec2 + HallAxis * along - HallSide * across;
            return new Vec3(at.x, at.y, s.z);
        }
        private readonly List<Agent> _toTalk = new List<Agent>();

        internal static bool BringToTalk(params Agent[] who)
        {
            var m = Current;
            if (m == null || who == null) return true;
            foreach (Agent a in who)
                if (a != null && a.IsActive() && !m._toTalk.Contains(a)) m._toTalk.Add(a);
            return true;
        }

        private const float HalderByAlong = 0.87f, HalderByAside = 0.74f;
        private bool _halderBack;

        private void TickBringToTalk()
        {
            if (_halderBack && !Talking)
            {
                _halderBack = false;
                if (_reckon == Reckon.None && _rebel == Rebel.None && !_reckoningAsked && _halder != null && _halder.IsActive())
                    HalderGuards(_countessOnCouch ? CouchBeside : LibraryBeside);
            }
            if (_toTalk.Count == 0) return;
            var who = _toTalk.ToList();
            _toTalk.Clear();
            Agent main = _player != null && _player.IsActive() ? _player : Agent.Main;
            if (main == null) return;
            Vec3 elderAt = _elder != null && _elder.IsActive() ? _elder.Position : main.Position + main.LookDirection;
            Vec2 ahead = Toward(main.Position, elderAt);
            Vec2 left = new Vec2(-ahead.y, ahead.x);
            foreach (Agent a in who)
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    bool her = ReferenceEquals(a, _countess), him = ReferenceEquals(a, _halder);
                    Vec2 f;
                    Vec3 to;
                    if (her)
                    {
                        to = CountessByThrone(out f);
                        if (a.Position.AsVec2.Distance(to.AsVec2) <= 0.8f) continue;
                    }
                    else if (him)
                    {
                        Vec3 c = CountessByThrone(out f);
                        Vec2 rel = c.AsVec2 - Throne.AsVec2;
                        float out_ = rel.x * HallSide.x + rel.y * HallSide.y >= 0f ? 1f : -1f;
                        Vec2 at = c.AsVec2 + HallAxis * HalderByAlong + HallSide * (out_ * HalderByAside);
                        to = new Vec3(at.x, at.y, c.z);
                        if (a.Position.AsVec2.Distance(to.AsVec2) <= 0.8f) continue;
                        _halderBack = true;
                    }
                    else
                    {

                        if (a.Position.AsVec2.Distance(main.Position.AsVec2) <= BringFrom) continue;
                        to = main.Position + new Vec3(left.x * BringAside + ahead.x * BringAhead, left.y * BringAside + ahead.y * BringAhead, 0f);
                        f = Toward(to, elderAt);
                    }
                    if (a.CurrentlyUsedGameObject != null) try { a.StopUsingGameObject(true); } catch { }
                    Vec3 p = FirstSpot(to, f);
                    a.TeleportToPosition(p);
                    a.DisableScriptedMovement();
                    a.LookDirection = new Vec3(f.x, f.y, 0f);
                    if (ReferenceEquals(a, _rowan)) _rowanHomeAfterTalk = true;
                    SotorLog.Info($"Blood Keep: {a.Name} brought to the Elder's talk, beside you.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Blood Keep: {a.Name} could not be brought to the talk ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private void TickRowanHome()
        {
            if (!_rowanHomeAfterTalk || Talking || _autoTalk >= 0f) return;
            _rowanHomeAfterTalk = false;
            if (_reckon != Reckon.None || _rebel != Rebel.None) return;

            if (_rowan != null && _rowan.IsActive() && _rowan.Position.AsVec2.Distance(_rowanHome.AsVec2) > 0.4f) WalkTo(_rowan, _rowanHome);
            _rowanPractice.Faced = false;
        }

        private const string RowanDummyPrefab = "sotor_rowan_training_dummy";
        private const float DummyLookFor = 5f;

        private Vec2 _rowanFace = new Vec2(-1f, 0f);
        private readonly SotorDummyPractice _rowanPractice = new SotorDummyPractice("Blood Keep");
        private readonly List<SotorDummyPractice> _trainees = new List<SotorDummyPractice>();

        private List<GameEntity> DummiesNear(Vec3 at)
        {
            var found = new List<GameEntity>();
            try
            {
                var all = new List<GameEntity>();
                Mission.Scene.GetEntities(ref all);
                foreach (GameEntity e in all)
                {
                    if (e == null || e.Parent != null || e.GetPrefabName() != RowanDummyPrefab) continue;
                    if (e.GlobalPosition.AsVec2.Distance(at.AsVec2) <= DummyLookFor) found.Add(e);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the training dummies were not found ({ex.GetType().Name}): {ex.Message}");
            }
            return found.OrderBy(d => d.GlobalPosition.AsVec2.Distance(at.AsVec2)).ToList();
        }

        private static GameEntity DummyBody(GameEntity root)
        {
            try
            {
                foreach (GameEntity c in root.GetChildren())
                    if (c != null && c.Name == "sotor_training_dummy") return c;
            }
            catch { }
            return root;
        }

        private float RowanReach()
        {
            Hero hero = SotorBloodKeep.RowanHero;
            return hero?.CharacterObject != null ? SotorDummyPractice.ReachOf(hero.CharacterObject, hero.BattleEquipment) : SotorDummyPractice.ReachOf(Character(SotorVampireHouse.RowanId));
        }

        internal static bool YardElder => CampaignBehaviors.SotorBloodPath.AtLeast(CampaignBehaviors.SotorBloodPath.Ascended)
                                          && (CampaignBehaviors.SotorBloodPath.Get(CampaignBehaviors.SotorBloodPath.KElderEnd) == 3
                                              || CampaignBehaviors.SotorBloodPath.Get(CampaignBehaviors.SotorBloodPath.KElderEnd) == 2);

        private const float ElderBehind = 4.2f, ElderAside = 0f;
        private const string YardCoffinPrefab = "sotor_tor_stone_crypt_roof_004_moss";

        private GameEntity NearestTopLevel(string prefab, Vec3 near, float within)
        {
            try
            {
                var all = new List<GameEntity>();
                Mission.Scene.GetEntities(ref all);
                return all.Where(e => e != null && e.Parent == null && e.GetPrefabName() == prefab && e.GlobalPosition.AsVec2.Distance(near.AsVec2) <= within)
                          .OrderBy(e => e.GlobalPosition.AsVec2.Distance(near.AsVec2)).FirstOrDefault();
            }
            catch { return null; }
        }
        private const string ElderStance = "act_conversation_closed_loop";
        private float _elderStanceIn;
        private bool _elderInYard;

        private void PlaceYard(Team team, Vec3 spawner, List<GameEntity> dummies, Vec2 forward)
        {
            if (!YardElder) return;
            try
            {

                bool trains = CampaignBehaviors.SotorBloodPath.Get(CampaignBehaviors.SotorBloodPath.KElderEnd) == 3;
                var free = dummies.Skip(_rowan != null && dummies.Count > 0 ? 1 : 0).Take(_rowan != null ? 1 : 2).ToList();
                CharacterObject bloodsworn = Troop(Bloodsworn);
                var spots = new List<Vec3>();
                var faces = new List<Vec2>();
                if (_rowan != null) { spots.Add(_rowanHome); faces.Add(_rowanFace); }
                float reach = SotorDummyPractice.ReachOf(bloodsworn);
                Vec2 face = SotorDummyPractice.YardFacing(dummies, spawner);
                foreach (GameEntity dummyRoot in free)
                {
                    Vec3 dummy = dummyRoot.GlobalPosition;
                    Vec3 at = SotorDummyPractice.PracticeSpot(dummy, face, spawner.z, reach);
                    spots.Add(at);
                    faces.Add(face);
                    if (!trains) continue;
                    Agent a = bloodsworn != null ? Spawn(bloodsworn, at, face, team, false) : null;
                    if (a == null) continue;
                    NoTalk(a);
                    _trainees.Add(new SotorDummyPractice("Blood Keep") { Agent = a, Home = at, Dummy = dummy, Target = DummyBody(dummyRoot), Face = face, SwingIn = 1f + MBRandom.RandomFloat * 4f });
                }
                if (bloodsworn == null) SotorLog.Warn($"Blood Keep: no {Bloodsworn} troop for the yard.");

                Hero elderHero = CampaignBehaviors.SotorMentorHeroes.Elder(false);
                CharacterObject elder = elderHero?.CharacterObject ?? Character(CampaignBehaviors.SotorMentorDialogs.VampireId);

                Vec3 middle = spots.Count > 0 ? new Vec3(spots.Average(p => p.x), spots.Average(p => p.y), spawner.z) : spawner;
                Vec2 theirWay = faces.Count > 0 ? Norm(new Vec2(faces.Average(f => f.x), faces.Average(f => f.y))) : forward;
                Vec2 theirLeft = new Vec2(-theirWay.y, theirWay.x);
                Vec3 stand = middle - theirWay.ToVec3() * ElderBehind + theirLeft.ToVec3() * ElderAside;

                GameEntity coffin = NearestTopLevel(YardCoffinPrefab, middle, 6f);
                if (coffin != null) stand = new Vec3(coffin.GlobalPosition.x, coffin.GlobalPosition.y, spawner.z);
                Vec2 watch = Toward(stand, middle);
                Equipment gear = (elderHero?.BattleEquipment ?? elder?.FirstBattleEquipment)?.Clone();
                if (gear != null) gear[EquipmentIndex.Head] = default(EquipmentElement);
                _elder = Spawn(elder, stand, watch, team, false, null, gear);
                _elderInYard = _elder != null && trains;
                SotorLog.Info($"Blood Keep: the yard: the Master-at-Arms {(_elderInYard ? "watching" : "MISSING")}, {_trainees.Count} Bloodsworn"
                              + $"{(_rowan != null ? " and Rowan" : "")} at {dummies.Count} dummies.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the yard failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickElderStance(float dt)
        {
            if (!_elderInYard || _elder == null || !_elder.IsActive() || Talking) return;
            _elderStanceIn -= dt;
            if (_elderStanceIn > 0f) return;
            _elderStanceIn = 1f;
            try
            {
                if (_elder.GetCurrentAction(0) != ActionIndexCache.Create(ElderStance))
                    _elder.SetActionChannel(0, ActionIndexCache.Create(ElderStance), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the Master-at-Arms' stance failed ({ex.GetType().Name}): {ex.Message}");
                _elderInYard = false;
            }
        }

        private void TickPractice(float dt)
        {
            _rowanPractice.Agent = _rowan;
            _rowanPractice.Home = _rowanHome;
            _rowanPractice.Face = _rowanFace;
            if (!_rowanPractice.Tick(dt, _autoTalk >= 0f || _rowanHomeAfterTalk || _sparring, Talking)) _rowan = null;
            foreach (SotorDummyPractice t in _trainees) t.Tick(dt, _sparring, Talking);
        }

        internal const string RowanSwordId = "sotor_vc_weapon_thsword_vampire_001";
        private const string FirstRowanSwordId = "sotor_empire_weapon_thsword_greatsword_002";
        private const string KRowanSword = "bp_rowan_sword", KRowanSwordV2 = "bp_rowan_sword_v2";

        private static EquipmentIndex SwordToRowan()
        {
            if (SotorBloodPath.Flag(KRowanSwordV2) || !SotorBloodKeep.RowanJoined) return EquipmentIndex.None;
            Hero hero = SotorBloodKeep.RowanHero;
            Equipment battle = hero?.BattleEquipment;
            ItemObject sword = MBObjectManager.Instance.GetObject<ItemObject>(RowanSwordId);
            if (battle == null || sword == null || !hero.IsAlive)
            {
                SotorLog.Warn($"Blood Keep: Rowan's sword not given ({(sword == null ? RowanSwordId + " missing" : "no Rowan")}).");
                return EquipmentIndex.None;
            }
            EquipmentIndex slot = EquipmentIndex.None, empty = EquipmentIndex.None;

            if (SotorBloodPath.Flag(KRowanSword))
                for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots && slot == EquipmentIndex.None; s++)
                    if (battle[s].Item?.StringId == FirstRowanSwordId) slot = s;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots && slot == EquipmentIndex.None; s++)
            {
                ItemObject item = battle[s].Item;
                if (item == null) { if (empty == EquipmentIndex.None) empty = s; continue; }
                if (item.ItemType == ItemObject.ItemTypeEnum.OneHandedWeapon || item.ItemType == ItemObject.ItemTypeEnum.TwoHandedWeapon
                    || item.ItemType == ItemObject.ItemTypeEnum.Polearm)
                    slot = s;
            }
            if (slot == EquipmentIndex.None) slot = empty != EquipmentIndex.None ? empty : EquipmentIndex.WeaponItemBeginSlot;
            EquipmentElement old = battle[slot];
            if (!old.IsEmpty && old.Item == sword)
            {
                SotorBloodPath.SetFlag(KRowanSword);
                SotorBloodPath.SetFlag(KRowanSwordV2);
                return EquipmentIndex.None;
            }
            if (!old.IsEmpty) MobileParty.MainParty?.ItemRoster?.AddToCounts(old, 1);
            battle[slot] = new EquipmentElement(sword);
            SotorBloodPath.SetFlag(KRowanSword);
            SotorBloodPath.SetFlag(KRowanSwordV2);
            SotorLog.Info($"Blood Keep: Rowan takes the {sword.Name} into {slot}{(old.IsEmpty ? "" : $" (his {old.Item?.Name} to your baggage)")}.");
            return slot;
        }

        internal const string RowanHelmId = "sotor_vc_head_helm_blood_knight_002";
        private const string RowanOldHelmId = "sotor_vc_head_helm_dh_templar_001", RowanWrongHelmId = "sotor_vc_head_helm_blood_knight_001",
            KRowanHelm = "bp_rowan_helm_v4";

        private static bool CountessWay => SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismCountess;
        private const string KRowanOwn = "bp_rowan_own_outfit";
        private static readonly (EquipmentIndex Slot, string Id)[] RowanOwn =
        {
            (EquipmentIndex.Head, RowanOldHelmId),
            (EquipmentIndex.Body, "sotor_vc_body_breastplate_dh_templar_001"),
            (EquipmentIndex.Cape, "sotor_vc_shoulder_pauldron_dh_templar_001"),
            (EquipmentIndex.Gloves, "sotor_vc_arm_gauntlet_dh_templar_001"),
            (EquipmentIndex.Leg, "sotor_vc_leg_boots_vc_dh_templar_001"),
        };

        private static readonly HashSet<string> OurRowanPieces = new HashSet<string>
        {
            "sotor_vc_head_helm_blood_knight_001", "sotor_vc_head_helm_blood_knight_002", "sotor_vc_body_armor_blood_knight_001",
            "sotor_vc_shoulder_pauldron_blood_knight_001", "sotor_vc_shoulder_pauldron_blood_knight_002",
            "sotor_vc_arm_gauntlet_blood_knight_001", "sotor_vc_leg_boots_red_duke",
        };

        internal static void HelmToRowan()
        {
            try
            {
                if (CountessWay || SotorBloodPath.Flag(KRowanOwn)) return;
                Hero hero = SotorBloodKeep.RowanHero;
                if (hero == null || !hero.IsAlive) return;
                int restored = 0;
                foreach (var (slot, id) in RowanOwn)
                {
                    ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                    if (item == null) continue;
                    foreach (Equipment eq in new[] { hero.BattleEquipment, hero.CivilianEquipment })
                    {
                        if (eq == null) continue;
                        string had = eq[slot].Item?.StringId;
                        if (had == null || !OurRowanPieces.Contains(had)) continue;
                        eq[slot] = new EquipmentElement(item);
                        restored++;
                    }
                }
                SotorBloodPath.SetFlag(KRowanOwn);
                if (restored > 0) SotorLog.Info($"Blood Keep: Rowan wears his own outfit again on the Elder's way ({restored} piece(s) of ours taken off).");
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: Rowan's own outfit failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private const string KRowanKnight = "bp_rowan_warden_armor";
        private static readonly (EquipmentIndex Slot, string Id)[] RowanSet =
        {
            (EquipmentIndex.Head, RowanHelmId),
            (EquipmentIndex.Body, "sotor_vc_body_armor_blood_knight_001"),
            (EquipmentIndex.Cape, "sotor_vc_shoulder_pauldron_blood_knight_002"),
            (EquipmentIndex.Gloves, "sotor_vc_arm_gauntlet_blood_knight_001"),
            (EquipmentIndex.Leg, "sotor_vc_leg_boots_red_duke"),
        };

        internal static void KnightToRowan(bool storyPoint = false)
        {
            try
            {

                if (SotorBloodPath.Flag(KRowanKnight) || !storyPoint || !CountessWay) return;
                Hero hero = SotorBloodKeep.RowanHero;
                if (hero == null || !hero.IsAlive) return;
                bool withYou = SotorBloodKeep.RowanJoined;
                int pieces = 0;
                foreach (var (slot, id) in RowanSet)
                {
                    ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                    if (item == null) { SotorLog.Warn($"Blood Keep: Rowan's knight's {id} is missing; that piece is skipped."); continue; }
                    foreach (Equipment eq in new[] { hero.BattleEquipment, hero.CivilianEquipment })
                    {
                        if (eq == null) continue;
                        EquipmentElement old = eq[slot];
                        if (old.Item == item) continue;
                        if (withYou && !old.IsEmpty && eq == hero.BattleEquipment) MobileParty.MainParty?.ItemRoster?.AddToCounts(old, 1);
                        eq[slot] = new EquipmentElement(item);
                        pieces++;
                    }
                }
                SotorBloodPath.SetFlag(KRowanKnight);
                SotorLog.Info($"Blood Keep: Rowan wears the Blood Warden's armor now ({pieces} piece(s) over his battle and civilian outfits; his old battle gear to your baggage).");
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: Rowan's knight's armor failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void PlaceRowan(Team team, Vec3 at, Vec2 face)
        {
            if (!SotorBloodKeep.RowanJoined) return;
            HelmToRowan();
            KnightToRowan();

            if (SotorBloodKeep.HalderBeaten) SwordToRowan();

            Hero hero = SotorBloodKeep.RowanHero;
            if (hero?.CharacterObject == null)
            {
                SotorLog.Warn("Blood Keep: Rowan joined but his hero was not found; he is not placed.");
                return;
            }
            if (!hero.IsAlive) return;
            SotorVampireHouse.FullHealth(hero);
            _rowan = Spawn(hero.CharacterObject, at, face, team, false);
            if (_rowan != null) _rowan.Health = _rowan.HealthLimit;
        }

        private Agent PlaceNotableAt(string role, string spawner, Vec3 at, Vec2 face, Team team)
        {
            Hero h = SotorBloodKeep.Notable(role);
            if (h?.CharacterObject == null) return null;

            StandingPoint point = UsePoints(name: spawner).FirstOrDefault();
            Equipment outfit = TradeOutfit(h, role);
            if (point != null)
            {
                Agent a = OnPoint(h.CharacterObject, point, team, true, "_villager", outfit);
                if (a != null) _posts.Add((a, point));
                return a;
            }
            Vec3 where = SpotOr(spawner, at, ref face);
            return Spawn(h.CharacterObject, where, face, team, true, null, outfit);
        }

        private readonly List<(Agent Agent, StandingPoint Point)> _posts = new List<(Agent, StandingPoint)>();
        private float _postsCheck;

        private void TickPosts(float dt)
        {
            if (_posts.Count == 0 || Talking) return;
            _postsCheck -= dt;
            if (_postsCheck > 0f) return;
            _postsCheck = 0.5f;
            foreach (var (a, point) in _posts)
            {
                try
                {
                    if (a == null || !a.IsActive() || point == null || a.CurrentlyUsedGameObject == point) continue;
                    if (point.HasUser && point.UserAgent != a) continue;
                    Vec3 to = point.GameEntity.GetGlobalFrame().origin;
                    if (a.Position.AsVec2.DistanceSquared(to.AsVec2) > 0.35f * 0.35f)
                    {
                        WalkTo(a, to);
                        continue;
                    }
                    a.DisableScriptedMovement();
                    a.UseGameObject(point, -1);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Blood Keep: a tradesman's way back to his post failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private static Equipment TradeOutfit(Hero h, string role)
        {
            if (role == SotorBloodKeep.Steward) return ChamberlainOutfit(h);
            try
            {
                CultureObject culture = h?.Culture;
                CharacterObject model = role == SotorBloodKeep.Smith ? (culture?.Blacksmith ?? Character("blacksmith_vlandia"))
                    : role == SotorBloodKeep.Merchant ? (culture?.Tavernkeeper ?? Character("tavernkeeper_vlandia")) : null;
                Equipment source = model?.FirstCivilianEquipment ?? model?.FirstBattleEquipment;
                if (source == null) return null;
                Equipment e = source.Clone();
                for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++) e[s] = default(EquipmentElement);

                e[EquipmentIndex.Head] = default(EquipmentElement);
                e[EquipmentIndex.Horse] = default(EquipmentElement);
                e[EquipmentIndex.HorseHarness] = default(EquipmentElement);
                return e;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: {h?.Name}'s working clothes failed ({ex.GetType().Name}): {ex.Message}; his own.");
                return null;
            }
        }

        private const string ChamberlainCoat = "khuzait_civil_coat", ChamberlainBoots = "khuzait_curved_boots";

        private static Equipment ChamberlainOutfit(Hero h)
        {
            try
            {
                Equipment source = h?.CivilianEquipment ?? h?.BattleEquipment;
                ItemObject coat = MBObjectManager.Instance.GetObject<ItemObject>(ChamberlainCoat);
                if (source == null || coat == null)
                {
                    SotorLog.Warn($"Blood Keep: the chamberlain's coat not found ({(coat == null ? "no item" : "no hero")}); his own clothes.");
                    return null;
                }
                ItemObject boots = MBObjectManager.Instance.GetObject<ItemObject>(ChamberlainBoots);
                Equipment e = source.Clone();
                for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumEquipmentSetSlots; s++) e[s] = default(EquipmentElement);
                e[EquipmentIndex.Body] = new EquipmentElement(coat);
                if (boots != null) e[EquipmentIndex.Leg] = new EquipmentElement(boots);
                return e;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: {h?.Name}'s coat failed ({ex.GetType().Name}): {ex.Message}; his own clothes.");
                return null;
            }
        }

        private UsableMachine _forge;
        private float _forgeCheck;

        private Agent PlaceSmith(Team team)
        {
            Hero h = SotorBloodKeep.Notable(SotorBloodKeep.Smith);
            if (h?.CharacterObject == null) return null;
            _forge = Mission.MissionObjects.OfType<UsableMachine>().FirstOrDefault(m => m.GetType().Name == "SmithingMachine");
            StandingPoint bellows = _forge?.PilotStandingPoint;
            if (bellows == null)
            {
                _forge = null;
                return null;
            }
            Agent a = OnPoint(h.CharacterObject, bellows, team, true, "_villager", TradeOutfit(h, SotorBloodKeep.Smith));
            if (a != null && a.GetComponent<CampaignAgentComponent>()?.AgentNavigator == null)
            {

                SotorLog.Warn("Blood Keep: the smith has no agent navigator; he stays off the forge.");
                try { a.StopUsingGameObject(false); } catch { }
                _forge = null;
            }
            if (a != null) SotorLog.Info($"Blood Keep: the smith works the forge ({_forge != null}).");
            return a;
        }

        private void TickSmith(float dt)
        {
            if (_forge == null || _smith == null || !_smith.IsActive()) return;
            _forgeCheck -= dt;
            if (_forgeCheck > 0f) return;
            _forgeCheck = 0.5f;
            try
            {
                if (_smith.CurrentlyUsedGameObject != null || Mission.Mode == MissionMode.Conversation) return;
                StandingPoint next = _forge.StandingPoints.FirstOrDefault(p => p != null && !p.IsDeactivated && !p.HasUser);
                if (next == null) return;
                Vec3 to = next.GameEntity.GetGlobalFrame().origin;
                if (_smith.Position.AsVec2.DistanceSquared(to.AsVec2) > 0.35f * 0.35f)
                {
                    WorldPosition wp = new WorldPosition(Mission.Scene, to);
                    _smith.SetScriptedPosition(ref wp, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
                    return;
                }
                _smith.DisableScriptedMovement();
                _smith.UseGameObject(next, -1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the smith's forge failed ({ex.GetType().Name}): {ex.Message}; he stays where he is.");
                _forge = null;
            }
        }

        private Agent _patroller;
        private Vec3 _patrolA, _patrolB;
        private bool _patrolToB;

        private void PlaceGuards(Team team)
        {
            CharacterObject warden = Troop(BloodWarden), knight = Troop(BloodKnight), exemplar = Troop(BloodExemplar);
            if (warden == null || knight == null) SotorLog.Warn($"Blood Keep: a guard troop is missing ({BloodWarden} {(warden != null ? "ok" : "MISSING")}, {BloodKnight} {(knight != null ? "ok" : "MISSING")}).");
            CharacterObject Turn(int i) => (i % 2 == 0 ? warden : knight) ?? warden ?? knight;
            int posts = 0, sleepers = 0, school = 0, talkers = 0;
            void Add(Agent g)
            {
                if (g == null) return;
                _guards.Add(g);
                NoTalk(g);
            }

            var used = new List<Vec3>();
            foreach (StandingPoint p in UsePoints(tag: "sp_guard_with_spear"))
            {
                Vec3 at = p.GameEntity.GlobalPosition;
                if (used.Any(u => u.DistanceSquared(at) < 0.36f)) continue;
                used.Add(at);
                Add(OnPoint(knight ?? warden, p, team, false, "_guard"));
                posts++;
            }
            foreach (StandingPoint p in UsePoints(name: "sp_guard_sleep"))
            {
                Add(OnPoint(warden ?? knight, p, team, false, "_guard"));
                sleepers++;
            }
            foreach (StandingPoint p in UsePoints(name: "sp_npc_instructor"))
            {
                Add(OnPoint(exemplar ?? knight, p, team, false, "_villager"));
                school++;
            }

            CharacterObject trainee = Troop(Bloodsworn) ?? warden ?? knight;
            foreach (StandingPoint p in UsePoints(name: "sp_npc_listener"))
            {
                Add(OnPoint(trainee, p, team, false, "_guard"));
                school++;
            }

            foreach (UsableMachine m in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (m.GameEntity.Name != "sp_guard" || !m.GameEntity.HasTag("sp_guard_unarmed") || m.GameEntity.HasTag("sp_guard_with_spear")) continue;
                foreach (StandingPoint p in m.StandingPoints.Where(sp => sp != null)) Add(OnPoint(Turn(talkers++), p, team, false, "_guard"));
            }
            List<StandingPoint> patrol = UsePoints(name: "sp_guard_patrol_simple");
            if (patrol.Count >= 2 && warden != null)
            {
                _patrolA = patrol[0].GameEntity.GlobalPosition;
                _patrolB = patrol[1].GameEntity.GlobalPosition;
                _patroller = Spawn(warden, _patrolA, Toward(_patrolA, _patrolB), team, false);
                if (_patroller != null)
                {
                    Add(_patroller);
                    _patrolToB = true;
                    WalkTo(_patroller, _patrolB);
                }
            }
            if (_guards.Count > 0)
            {
                SotorLog.Info($"Blood Keep: the guards on the scene's spawners: {posts} on posts, {sleepers} asleep, {school} at the instructor's, "
                              + $"{talkers} practicing, {(_patroller != null ? 1 : 0)} on patrol.");
                return;
            }

            List<CharacterObject> troops = SotorBloodKeep.B?.GuardTroops(MostGuards) ?? new List<CharacterObject>();
            for (int i = 0; i < troops.Count && i < GuardSpots.Length; i++) Add(Spawn(troops[i], GuardSpots[i].At, GuardSpots[i].Facing, team, false));
        }

        private void TickPatrol()
        {
            if (_patroller == null || !_patroller.IsActive() || Talking) return;
            Vec3 target = _patrolToB ? _patrolB : _patrolA;
            if (_patroller.Position.AsVec2.DistanceSquared(target.AsVec2) > 1.4f * 1.4f) return;
            _patrolToB = !_patrolToB;
            WalkTo(_patroller, _patrolToB ? _patrolB : _patrolA);
        }

        private StandingPoint FindThroneSeat()
        {
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (!(machine is Chair) || machine.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                bool throne = machine.GameEntity.HasTag("sp_throne")
                              || machine.StandingPoints.Any(p => p.GameEntity.HasTag("sp_throne")
                                                                 || (p.GameEntity.Parent != null && p.GameEntity.Parent.IsValid && p.GameEntity.Parent.HasTag("sp_throne")));
                if (!throne) continue;
                return machine.StandingPoints.FirstOrDefault(p => p.GameEntity.Name.Contains("front") && !p.GameEntity.HasTag("alternative"))
                       ?? machine.StandingPoints[0];
            }
            SotorLog.Warn("Blood Keep: no throne seat (sp_throne) found; the Elder stands before it.");
            return null;
        }

        private static void ReadyToSit(Agent agent)
        {
            if (agent == null || !agent.IsActive()) return;
            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
            try { SotorMythicBaseMission.GiveBandActions(agent, "_villager"); } catch { }
        }

        private static void Seat(Agent agent, StandingPoint point)
        {
            if (agent == null || point == null) return;
            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the Elder's navigator failed ({ex.GetType().Name}): {ex.Message}"); }
            SotorMythicBaseMission.GiveBandActions(agent, "_villager");
            try { agent.UseGameObject(point, -1); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the Elder could not take the throne ({ex.GetType().Name}): {ex.Message}"); }
        }

        private float _seatCheck;

        private void KeepSeated(float dt)
        {
            if (Talking) return;
            _seatCheck += dt;
            if (_seatCheck < 1f) return;
            _seatCheck = 0f;
            if (_throneSeat != null && _elder != null && _elder.IsActive() && _elder.CurrentlyUsedGameObject != _throneSeat && !_throneSeat.HasUser)
                Try("the Elder back to the throne", () => SotorGravemootPreview.WalkThenSit(_elder, _throneSeat, _walking));
            if (_countessOnCouch && _countessSeat != null && _countess != null && _countess.IsActive() && _reckon == Reckon.None && _rebel == Rebel.None)
            {
                if (_countess.CurrentlyUsedGameObject != _countessSeat && !_countessSeat.HasUser)
                    Try("the Countess back to her couch", () => SotorGravemootPreview.WalkThenSit(_countess, _countessSeat, _walking));
                else Try("the Countess's cushion", LiftCountess);
            }
        }

        internal static bool SpellsOn(Mission mission) =>
            Current != null && mission != null && ReferenceEquals(Current.Mission, mission) && Current.Mode != Visit.Fight;

        private float _peaceTimer;

        private void TickPeace(float dt)
        {
            if (Mode == Visit.Fight || _reckon != Reckon.None || SotorKeepSpar.BansMagic(Mission)) return;
            _peaceTimer -= dt;
            if (_peaceTimer > 0f) return;
            _peaceTimer = 1f;
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a == Agent.Main) continue;
                if (a.CurrentMortalityState != Agent.MortalityState.Invulnerable)
                    try { a.SetMortalityState(Agent.MortalityState.Invulnerable); } catch { }
            }
        }

        private StandingPoint _countessSeat;
        private bool _countessOnCouch, _couchAfterTalk, _talkedCountess;
        private int _lifts;

        private StandingPoint FindNamedSeat(string name)
        {
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (!(machine is Chair || machine is UsablePlace) || machine.StandingPoints == null) continue;
                foreach (StandingPoint point in machine.StandingPoints)
                {
                    if (point == null) continue;

                    var e = point.GameEntity;
                    for (int depth = 0; depth < 8 && e != null && e.IsValid; depth++)
                    {
                        if (e.Name == name) return point;
                        e = e.Parent;
                    }
                }
            }
            SotorLog.Warn($"Blood Keep: no seat named {name} in the keep.");
            return null;
        }

        private void LiftCountess()
        {
            if (_countess == null || !_countess.IsActive() || _countessSeat == null || _countess.CurrentlyUsedGameObject != _countessSeat) return;
            if (_countessSeat is SandBox.Objects.AnimationPoints.AnimationPoint seat && !seat.IsArriveActionFinished) return;
            float seatZ = _countessSeat.GameEntity.GlobalPosition.z;
            Vec3 at = _countess.Position;
            if (at.z >= seatZ + CountessLift - 0.03f) return;
            _countess.TeleportToPosition(new Vec3(at.x, at.y, seatZ + CountessLift));
            if (++_lifts == 1) SotorLog.Info($"Blood Keep: the Countess lifted {CountessLift:0.00} m onto her couch (z was {at.z:0.00}).");
        }

        private void TickCountessCouch()
        {
            if (!_couchAfterTalk || _countess == null || !_countess.IsActive()) return;
            if (Talking)
            {
                if (Campaign.Current?.ConversationManager?.ConversationAgents?.Any(a => (object)a == _countess) == true) _talkedCountess = true;
                return;
            }
            if (!_talkedCountess) return;
            _couchAfterTalk = false;
            CountessToCouch("after your talk in the library");
        }

        private void CountessToCouch(string why)
        {
            _countessSeat = _countessSeat ?? FindNamedSeat(CountessSeatName);
            if (_countessSeat == null) return;
            try { _countess.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
            SotorMythicBaseMission.GiveBandActions(_countess, "_villager");
            _countessOnCouch = true;
            _seatCheck = 1f;
            HalderGuards(CouchBeside);
            SotorLog.Info($"Blood Keep: the Countess goes to her couch ({why}).");
        }

        private const int CrowdCap = 32;

        private void SetUpKnighting(Team team)
        {
            Vec2 toYou = HalderFacing;
            Vec3 elderAt = HalderSpot;
            Vec3 youAt = FirstSpot(HalderSpot + new Vec3(toYou.x * 2.2f, toYou.y * 2.2f, 0f), -toYou);
            Vec3 center = (elderAt + youAt) * 0.5f;
            SpawnPlayer(team, youAt, -toYou, !KeepCivilian);
            _elder = Spawn(Character(CampaignBehaviors.SotorMentorDialogs.VampireId), elderAt, toYou, team, false);
            Vec2 cFace = Toward(CountessNearThrone, youAt);
            Vec3 cAt = SpotOr(SpCountessTalk, CountessNearThrone, ref cFace);
            _countess = Spawn(Character(CampaignBehaviors.SotorMentorHeroes.CountessId), cAt, Toward(cAt, center), team, KeepCivilian);
            var taken = new List<Vec3> { elderAt, youAt, cAt };
            if (SotorBloodKeep.HalderTurned)
            {
                Vec3 hAt = FirstSpot(cAt + new Vec3(-toYou.x * 0.7f + HallSide.x * 0.9f, -toYou.y * 0.7f + HallSide.y * 0.9f, 0f), toYou);
                _halder = Spawn(HalderCharacter(), hAt, Toward(hAt, center), team, KeepCivilian);
                taken.Add(hAt);
            }
            List<Vec3> spots = CrowdSpots(toYou, taken);

            if (!SotorBloodKeep.CeremonyOver) spots.RemoveAll(p => !KeepBandClear(p));
            int s = 0;
            Hero rowan = SotorBloodKeep.RowanJoined ? SotorBloodKeep.RowanHero : null;
            if (rowan != null && rowan.IsAlive && s < spots.Count)
            {
                Vec3 at = spots[s++];
                PlaceRowan(team, at, Toward(at, center));
            }
            foreach (Hero lord in SotorBloodPath.TurnedLords())
            {
                if (s >= spots.Count) break;
                Vec3 at = spots[s++];
                Agent a = Spawn(lord.CharacterObject, at, Toward(at, center), team, false);
                if (a != null) _lords.Add(a);
            }

            if (!SotorBloodKeep.CeremonyOver)
            {
                try { StartKeepBand(); }
                catch (Exception ex) { SotorLog.Warn($"Blood Keep: the knighting's band failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            AutoTalk(_elder, 1.2f, "the knighting");
            SotorLog.Info($"Blood Keep: the knighting at dusk on the Arch Lector's spots: {spots.Count} places, Rowan {(_rowan != null ? "in" : "not")}, "
                          + $"{_lords.Count} blooded lord(s), no kindred filling.");
        }

        internal static readonly Vec3 KeepBandAt = new Vec3(25.47f, 61.71f, 21.70f);
        internal static readonly Vec2 KeepBandFacing = new Vec2(0.19f, 0.98f);
        private const float KeepBandClearX = 2.4f, KeepBandClearY = 1.9f;

        private static bool KeepBandClear(Vec3 p) =>
            Math.Abs(p.x - KeepBandAt.x) >= KeepBandClearX || Math.Abs(p.y - KeepBandAt.y) >= KeepBandClearY;
        private const float KeepBandMin = 18f, KeepBandMax = 80f, KeepBandEar = 6f, KeepBandHeard = 35f;
        private GameEntity _keepBandEntity;
        private MusicianGroup _keepBand;
        private SoundEvent _keepBandTrack;
        private readonly List<Agent> _musicians = new List<Agent>();

        private void StartKeepBand()
        {
            Scene scene = Mission.Scene;
            float floor = scene.GetGroundHeightAtPosition(KeepBandAt);
            if (float.IsNaN(floor) || Math.Abs(floor - KeepBandAt.z) > 1.5f) floor = KeepBandAt.z;
            Vec2 face = KeepBandFacing.Normalized();
            Mat3 rotation = Mat3.Identity;
            rotation.RotateAboutUp(MathF.Atan2(-face.x, face.y));
            _keepBandEntity = GameEntity.Instantiate(scene, "sp_npc_musicians_c", new MatrixFrame(rotation, new Vec3(KeepBandAt.x, KeepBandAt.y, floor)));
            _keepBand = _keepBandEntity?.GetFirstScriptOfType<MusicianGroup>();
            if (_keepBand == null)
            {
                SotorLog.Warn($"Blood Keep: the knighting's band could not be made ({(_keepBandEntity == null ? "no prefab sp_npc_musicians_c" : "no MusicianGroup on it")}).");
                return;
            }
            List<SandBox.Objects.SettlementMusicData> songs = SotorVampireHouse.BandSongs();
            if (songs.Count == 0)
            {
                SotorLog.Warn("Blood Keep: none of the band's songs are loaded; no band.");
                return;
            }
            _keepBand.SetPlayList(songs);
            int which = 0;
            foreach (var point in _keepBand.StandingPoints.OfType<SandBox.Objects.AnimationPoints.PlayMusicPoint>())
            {
                if (which >= 2) break;
                Agent a = SotorVampireHouse.SpawnServantMusician(Mission, Mission.PlayerTeam, point.GameEntity.GetGlobalFrame(), which++);
                if (a == null) continue;
                try { a.UseGameObject(point, -1); }
                catch (Exception ex) { SotorLog.Warn($"Blood Keep: a musician could not take his point ({ex.GetType().Name}): {ex.Message}"); }
                NoTalk(a);
                _musicians.Add(a);
            }
            SotorLog.Info($"Blood Keep: the knighting's band by the hall's south wall at ({KeepBandAt.x:0.0}, {KeepBandAt.y:0.0}), facing the crowd: {_musicians.Count} musician(s) "
                          + $"(the Elder's servants), {songs.Count} song(s).");
        }

        private void TickKeepBand()
        {
            if (_keepBand == null || SotorVampireHouseBandTrack == null) return;
            try
            {
                SoundEvent track = SotorVampireHouseBandTrack.GetValue(_keepBand) as SoundEvent;
                if (track == null) { _keepBandTrack = null; return; }
                if (!ReferenceEquals(track, _keepBandTrack))
                {
                    _keepBandTrack = track;
                    Vec3 was = track.GetEventMinMaxDistance();
                    track.SetEventMinMaxDistance(new Vec3(Math.Max(was.x, KeepBandMin), Math.Max(was.y, KeepBandMax), was.z));
                }
                Vec3 band = _keepBandEntity.GlobalPosition, at = band;
                Agent main = Agent.Main;
                if (main != null && main.IsActive())
                {
                    Vec3 ear = main.GetEyeGlobalPosition();
                    Vec3 toBand = band - ear;
                    float far = toBand.Length;
                    if (far > KeepBandEar && far < KeepBandHeard) at = ear + toBand * (KeepBandEar / far);
                }
                track.SetPosition(at);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the band's sound could not be adjusted ({ex.GetType().Name}): {ex.Message}");
                _keepBand = null;
            }
        }

        private static readonly System.Reflection.FieldInfo SotorVampireHouseBandTrack =
            typeof(MusicianGroup).GetField("_trackEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private const float CrowdSpacing = 1.5f;
        private const int CrowdInnerRings = 2;

        private List<Vec3> CrowdSpots(Vec2 toYou, List<Vec3> taken)
        {
            List<Vec3> raw = SpotsAround(BandMuster, toYou, CrowdCap * 2 + 12, CrowdSpacing);
            Vec2 side = new Vec2(-toYou.y, toYou.x);
            raw.RemoveAll(p =>
            {
                Vec2 d = p.AsVec2 - HalderSpot.AsVec2;
                float ahead = d.x * toYou.x + d.y * toYou.y, across = Math.Abs(d.x * side.x + d.y * side.y);
                return d.LengthSquared < 0.8f || (ahead > -0.6f && across < 1.5f) || taken.Any(t => t.AsVec2.DistanceSquared(p.AsVec2) < 1.0f);
            });
            float Along(Vec3 p) => (p.x - BandMuster.x) * toYou.x + (p.y - BandMuster.y) * toYou.y;
            float Across(Vec3 p) => (p.x - BandMuster.x) * side.x + (p.y - BandMuster.y) * side.y;
            int Ring(Vec3 p) => (int)Math.Round(Math.Max(Math.Abs(Along(p)), Math.Abs(Across(p))) / CrowdSpacing);

            raw.RemoveAll(p => Along(p) < -0.4f);
            raw.RemoveAll(p => Ring(p) < CrowdInnerRings);

            List<Vec3> Side(bool left) => raw.Where(p => (Across(p) < 0f) == left)
                .OrderBy(Ring).ThenBy(p => p.DistanceSquared(BandMuster)).ToList();
            List<Vec3> l = Side(true), r = Side(false);
            var ordered = new List<Vec3>();
            for (int i = 0; i < Math.Max(l.Count, r.Count); i++)
            {
                if (i < l.Count) ordered.Add(l[i]);
                if (i < r.Count) ordered.Add(r[i]);
            }
            return ordered.Take(CrowdCap).ToList();
        }

        private void EndCeremonyNow()
        {
            SotorBloodKeep.EndCeremony();
            SotorBloodKeep.OpenAfterThisMission(LeaveKeepToMap);
            SotorLog.Info("Blood Keep: the knighting's evening is over; you are shown out to the map.");
            _leaving = true;
            Mission mission = Mission;
            SotorNextFrame.Run(() => SotorVampireHouse.ShowOut(mission));
        }

        private static void LeaveKeepToMap()
        {
            try
            {
                if (TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.Current != null) TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.Finish(true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: leaving the keep after the knighting failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Remove(Agent a)
        {
            try { if (a != null && a.IsActive()) a.FadeOut(true, false); } catch { }
        }

        private bool _leaving;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_leaving) return;
            try
            {
                if (_fade != 0) TickFade(dt);
                TickWaysOut();
                if (Mode == Visit.Fight)
                {
                    if (Phase == Beat.Approach || Phase == Beat.PreTalk || Phase == Beat.Fighting) _elderFury?.Tick(Mission);
                    TickFight(dt);
                    return;
                }

                if (_reckoningAsked && !Talking)
                {
                    _reckoningAsked = false;
                    Try("the Countess's reckoning", BeginReckoning);
                }
                if (KfTickDeath()) return;
                if (TickReckoning(dt)) return;
                if (TickRebel(dt)) return;
                TickMoon();
                if (_autoTalk >= 0f && !Talking)
                {
                    _autoTalk -= dt;
                    if (_autoTalk < 0f) Talk(_autoTalkWith, _autoTalkWhat);
                }
                if (_ceremonyEndAsked && !Talking)
                {
                    _ceremonyEndAsked = false;
                    EndCeremonyNow();
                }
                TickPeace(dt);
                TickKeepBand();
                TickRowanHome();
                TickPractice(dt);
                TickBringToTalk();
                TickElderStance(dt);
                TickCountessCouch();
                TickPatrol();
                KeepSeated(dt);
                TickSmith(dt);
                TickPosts(dt);
                TickToTheChallenge();
                TickKneel();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _challengeAfterTalk;

        private static ActionIndexCache _kneelAct;
        private static bool _kneelMade;
        private bool _kneeling;

        internal static void KneelPlayer()
        {
            if (Current == null) return;
            Current._kneeling = true;
            Current.HoldKneel(true);
            SotorLog.Info("Blood Keep: \"Kneel.\" You kneel before the Elder.");
        }

        internal static void RisePlayer()
        {
            if (Current == null || !Current._kneeling) return;
            Current._kneeling = false;
            try { Agent.Main?.SetActionChannel(0, ActionIndexCache.act_none, true, 0UL, 0f, 1f, 0.4f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
            SotorLog.Info("Blood Keep: \"Then rise, knight.\" You stand.");
        }

        private void HoldKneel(bool force)
        {
            Agent p = Agent.Main;
            if (p == null || !p.IsActive()) return;
            try
            {
                if (!_kneelMade) { _kneelAct = ActionIndexCache.Create("act_crouch_walk_idle_unarmed"); _kneelMade = true; }
                if (!force && p.GetCurrentAction(0) == _kneelAct) return;
                p.SetActionChannel(0, _kneelAct, true, 0UL, 0f, 1f, 0.4f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch { }
        }

        private void TickKneel()
        {
            if (!_kneeling) return;
            if (!Talking) { RisePlayer(); return; }
            HoldKneel(false);
        }

        internal static void ToTheChallenge() { if (Current != null) Current._challengeAfterTalk = true; }

        private void TickToTheChallenge()
        {
            if (!_challengeAfterTalk || Talking || _fade != 0) return;
            _challengeAfterTalk = false;
            SotorLog.Info("Blood Keep: the Elder's challenge accepted; the hall is made ready.");
            FadeThrough(() =>
            {
                CampaignBehaviors.SotorBloodKeep.OpenAfterThisMission(() => SotorCountessNight.Open(SotorCountessNight.Mode.Challenge));
                Leave("the Elder's challenge");
            }, null);
        }

        private void Leave(string why)
        {
            if (_leaving) return;
            _leaving = true;
            SotorLog.Info($"Blood Keep: leaving the keep ({why}).");
            Mission.EndMission();
        }

        private Action _inBlack, _afterFade;
        private int _fade;
        private float _fadeTimer;
        private const float FadeOutTime = 0.8f, BlackTime = 1.2f, FadeInTime = 1.5f;

        private void FadeThrough(Action inBlack, Action afterFade)
        {
            _inBlack = inBlack;
            _afterFade = afterFade;
            _fade = 1;
            _fadeTimer = 0f;
        }

        private void TickFade(float dt)
        {
            _fadeTimer += dt;
            switch (_fade)
            {
                case 1:
                    FadeOut(FadeOutTime);
                    _fade = 2;
                    _fadeTimer = 0f;
                    break;
                case 2:
                    if (_fadeTimer < FadeOutTime + 0.1f) break;
                    Try("a step in the dark", () => _inBlack?.Invoke());
                    _fade = 3;
                    _fadeTimer = 0f;
                    break;
                case 3:
                    if (_fadeTimer < BlackTime) break;
                    FadeIn(FadeInTime);
                    _fade = 4;
                    _fadeTimer = 0f;
                    break;
                case 4:
                    if (_fadeTimer < FadeInTime * 0.5f) break;
                    _fade = 0;
                    Action after = _afterFade;
                    _inBlack = _afterFade = null;
                    Try("a step after the fade", () => after?.Invoke());
                    break;
            }
        }

        private void FadeOut(float seconds)
        {
            try
            {
#if BL13
                Mission.GetMissionBehavior<MissionCameraFadeView>()?.BeginFadeOut(seconds);
#else
                ScreenFadeController.BeginFadeOut(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the fade to black failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void FadeIn(float seconds)
        {
            try
            {
#if BL13
                Mission.GetMissionBehavior<MissionCameraFadeView>()?.BeginFadeIn(seconds);
#else
                ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the fade in failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {what} failed ({ex.GetType().Name}): {ex.Message}"); }
        }
    }

    [ViewCreatorModule]
    public class SotorBloodKeepViewCreator
    {
        [ViewMethod(SotorBloodKeepMission.MissionName)]
        public static MissionView[] OpenKeep(Mission mission)
        {
            return new List<MissionView>
            {
                new SandBox.View.Missions.MissionCampaignView(),
                new SandBox.View.Missions.MissionConversationCameraView(),
                SandBox.View.SandBoxViewCreator.CreateMissionConversationView(mission),
                new SandBox.View.Missions.MissionSingleplayerViewHandler(),
                ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                ViewCreator.CreateOptionsUIHandler(),
                ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                ViewCreator.CreateSingleplayerMissionKillNotificationUIHandler(),
                ViewCreator.CreateMissionMainAgentEquipmentController(mission),
                ViewCreator.CreateMissionMainAgentEquipDropView(mission),
                ViewCreator.CreateMissionAgentLockVisualizerView(mission),
                ViewCreator.CreateMissionLeaveView(),

                new SotorBattleMusicView(false, quietBetween: false),
            }.ToArray();
        }
    }
}
