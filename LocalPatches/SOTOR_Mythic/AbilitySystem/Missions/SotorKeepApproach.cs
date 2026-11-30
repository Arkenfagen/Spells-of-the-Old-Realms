using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.AgentBehaviors;
using SandBox.Missions.MissionLogics;
using SandBox.Objects.Usables;
using SandBox.View;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Objects;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorKeepApproach : MissionLogic
    {
        internal const string MissionName = "SotorKeepApproach";
        private const string Where = "Keep approach";
        private const float CapturedAfter = 3f, NearFight = 25f, AwayFromYou = 20f;
        private const float TownSpacing = 20f, CastleSpacing = 15f, StandingShare = 0.3f;
        private const int MostGuards = 40, TownStreetGuards = 20, CastleStreetGuards = 12;
        private static readonly string[] SpawnTags = { "spawnpoint_player_outside", "sp_player_ambush", "spawnpoint_player" };

        internal static SotorKeepApproach Current;

        private readonly Settlement _settlement;
        private readonly Location _center;
        private readonly Hero _target;
        private SotorStealthRules _rules;
        private Team _hostile;
        private readonly List<Vec3> _doors = new List<Vec3>();
        private bool _arrived, _playerDown, _started;
        private float _downTimer;

        internal static bool InMission(Mission m) => Current != null && m != null && ReferenceEquals(Current.Mission, m);

        internal static bool SpellsOn(Mission m) => InMission(m);

        internal static bool SparesHero(BasicCharacterObject c) =>
            c != null && c.IsHero && !c.IsPlayerCharacter && Current != null && InMission(Mission.Current);

        internal static bool StartRoused;
        private static bool _openFromKeep;
        private bool _fromKeep;
        private Location _hallLocation;
        private object _hallLock;
        private static readonly System.Reflection.FieldInfo HallLockField =
            HarmonyLib.AccessTools.Field(typeof(Location), "_playerCanEnterDelegate");

        public static void Open() => Open(false);

        public static void Open(bool fromKeep)
        {
            _openFromKeep = fromKeep;

            if (!fromKeep) SotorKeepInfiltration.ChargedStreets = SotorKeepInfiltration.ChargedHall = false;
            Settlement s = Settlement.CurrentSettlement;

            Hero target = SotorKeepInfiltration.NightTarget;
            Location center = LocationComplex.Current?.GetLocationWithId("center");
            if (s == null || target == null || center == null)
            {
                SotorLog.Warn($"{Where}: cannot open (settlement {s?.Name}, target {target?.Name}, streets {(center != null)}).");
                return;
            }
            int wall = s.Town?.GetWallLevel() ?? 1;
            string scene = center.GetSceneName(wall);
            string levels = Campaign.Current.Models.LocationModel.GetCivilianUpgradeLevelTag(wall);
            SotorKeepInfiltrationBehavior.PrepareStreets(center, target);
            SotorKeepInfiltrationBehavior.Launching = true;
            Campaign.Current.GameMenuManager.NextLocation = center;
            Campaign.Current.GameMenuManager.PreviousLocation = null;
            SotorLog.Info($"{Where}: into {s.Name}'s streets by night ({scene}, {levels}) for {target.Name}.");
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(scene, levels, false, DecalAtlasGroup.All);
            rec.DisableCorpseFadeOut = true;
            MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new MissionSettlementPrepareLogic(),
                new BasicLeaveMissionLogic(),
                new LeaveMissionLogic(),
                new SandBoxMissionHandler(),
                new BattleAgentLogic(),
                new MountAgentLogic(),
                new MissionAgentLookHandler(),
                new MissionAgentPanicHandler(),
                new AgentHumanAILogic(),
                new MissionConversationLogic(),
                new MissionAgentHandler(),
                new MissionLocationLogic(center),
                new HeroSkillHandler(),
                new MissionFacialAnimationHandler(),
                new MissionHardBorderPlacer(),
                new MissionBoundaryPlacer(),
                new MissionBoundaryCrossingHandler(10f),
                new StealthAreaMissionLogic(),
                new CorpseDraggingMissionLogic(),
                new VisualTrackerMissionBehavior(),
                new EquipmentControllerLeaveLogic(),
                new BattleSurgeonLogic(),
                new StealthPatrolPointMissionLogic(),
                new SotorStealthRules(Where),
                new SotorKeepApproach(s, center, target),
            }.ToArray(), true, true);
        }

        public SotorKeepApproach(Settlement settlement, Location center, Hero target)
        {
            _settlement = settlement;
            _center = center;
            _target = target;
            _fromKeep = _openFromKeep;
            _openFromKeep = false;
            Current = this;
        }

        private void UnlockHall()
        {
            try
            {
                _hallLocation = LocationComplex.Current?.GetLocationWithId("lordshall");
                if (_hallLocation == null || HallLockField == null) return;
                _hallLock = HallLockField.GetValue(_hallLocation);
                HallLockField.SetValue(_hallLocation, new CanUseDoor((lc, loc) => true));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the keep's door could not be unlocked ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void RelockHall()
        {
            try { if (_hallLocation != null && HallLockField != null) HallLockField.SetValue(_hallLocation, _hallLock); } catch { }
            _hallLocation = null;
        }

        public override void OnCreated()
        {
            base.OnCreated();
            Mission.DoesMissionRequireCivilianEquipment = false;
            try { if (CampaignMission.Current != null) CampaignMission.Current.Location = _center; } catch { }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                Mission.SetMissionMode(MissionMode.Stealth, true);
                Mission.IsInventoryAccessible = false;
                Mission.IsQuestScreenAccessible = false;
                Mission.IsKingdomWindowAccessible = false;
                var handler = Mission.GetMissionBehavior<MissionAgentHandler>();
                Mission.AllowAiTicking = false;
                GameEntity spawn = null;
                string spawnTag = null;
                foreach (string tag in SpawnTags)
                {
                    spawn = Mission.Scene.FindEntityWithTag(tag);
                    if (spawn != null) { spawnTag = tag; break; }
                }
                SandBoxHelpers.MissionHelper.SpawnPlayer(spawn, civilianEquipment: false, noHorses: true);
                handler?.SpawnLocationCharacters();
                Mission.AllowAiTicking = true;
                SotorKeepInfiltrationBehavior.Launching = false;
                try { Agent.Main?.UpdateSpawnEquipmentAndRefreshVisuals(Hero.MainHero.StealthEquipment); }
                catch (Exception ex) { SotorLog.Warn($"{Where}: your stealth gear was not put on ({ex.GetType().Name}): {ex.Message}"); }

                MatrixFrame? keepDoor = null;
                if (handler?.TownPassageProps != null)
                    foreach (UsableMachine door in handler.TownPassageProps)
                    {
                        if (door is Passage p && p.ToLocation?.StringId == "lordshall")
                        {
                            _doors.Add(door.GameEntity.GetGlobalFrame().origin);
                            foreach (StandingPoint sp in door.StandingPoints)
                            {
                                MatrixFrame f = sp.GameEntity.GetGlobalFrame();
                                _doors.Add(f.origin);
                                if (keepDoor == null) keepDoor = f;
                            }
                            continue;
                        }
                        try { door.Deactivate(); } catch { }
                    }
                UnlockHall();

                if (_fromKeep && keepDoor != null && Agent.Main != null)
                {
                    MatrixFrame f = keepDoor.Value;
                    Vec2 away = -f.rotation.f.AsVec2;
                    away = away.LengthSquared > 0.01f ? away.Normalized() : Vec2.Forward;
                    Agent.Main.TeleportToPosition(f.origin + new Vec3(away.x * 0.8f, away.y * 0.8f, 0f));
                    Agent.Main.LookDirection = new Vec3(away.x, away.y, 0f);
                    spawnTag = "the keep's door";
                }
                _rules = Mission.GetMissionBehavior<SotorStealthRules>();
                SetUpStreets();
                _started = true;
                SotorKeepInfiltration.SetNames();

                if (!_fromKeep && !SotorKeepInfiltration.FlameNight)
                    MBInformationManager.AddQuickInformation(SotorText.GetObject("sotor_vp2_ki_goal"));
                if (StartRoused)
                {
                    StartRoused = false;
                    _rules?.RaiseAlarmNow();
                }
                SotorLog.Info($"{Where}: you start at {spawnTag ?? "the scene's origin (no spawn tag found)"}; the keep's door {(_doors.Count > 0 ? "found" : "NOT FOUND")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"{Where}: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void SetUpStreets()
        {
            Team mine = Mission.PlayerTeam;
            _hostile = Mission.PlayerEnemyTeam;
            if (_hostile == null || _hostile == mine)
            {
                BattleSideEnum side = mine != null && mine.Side == BattleSideEnum.Defender ? BattleSideEnum.Attacker : BattleSideEnum.Defender;
                _hostile = Mission.Teams.Add(side, 0xFF5A0A0Au, 0xFF140404u);
            }
            if (mine != null)
            {
                _hostile.SetIsEnemyOf(mine, true);
                mine.SetIsEnemyOf(_hostile, true);
            }
            int lords = 0, guards = 0, out_ = 0, sent = 0, folk = 0;
            var ownGuards = new List<Agent>();
            var townsfolk = new List<Agent>();
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a.IsMainAgent) continue;
                CharacterObject c = a.Character as CharacterObject;
                if (c == null) continue;
                if (c.IsHero)
                {
                    Hero h = c.HeroObject;

                    if (h == _target || SotorKeepInfiltrationBehavior.KeptOut(h))
                    {
                        try { if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(false); } catch { }
                        try { a.FadeOut(true, false); } catch { }
                        out_++;
                        continue;
                    }
                    Watch(a);
                    lords++;
                }
                else if (c.Occupation == Occupation.Soldier || c.Occupation == Occupation.Guard || c.Occupation == Occupation.PrisonGuard)
                {
                    ownGuards.Add(a);
                }
                else townsfolk.Add(a);
            }

            foreach (Agent t in townsfolk) if (_rules != null && _rules.AddTownsfolk(t, _hostile)) folk++;

            int most = _settlement != null && _settlement.IsCastle ? CastleStreetGuards : TownStreetGuards;

            if (SotorKeepInfiltration.FlameNight) most *= 2;
            while (ownGuards.Count > most)
            {
                Agent extra = ownGuards[MBRandom.RandomInt(ownGuards.Count)];
                ownGuards.Remove(extra);
                try { if (extra.CurrentlyUsedGameObject != null) extra.StopUsingGameObject(false); } catch { }
                try { extra.FadeOut(true, false); } catch { }
                sent++;
            }
            foreach (Agent g in ownGuards)
            {
                Watch(g);
                guards++;
            }
            int added = PostGuards(most - guards);
            SotorLog.Info($"{Where}: {lords} lord(s) in the streets{(out_ > 0 ? $" ({out_} kept out)" : "")}, {guards} guard(s) of the town's own"
                          + $"{(sent > 0 ? $" ({sent} more sent away)" : "")} and {added} posted (at most {most}); {folk} of {townsfolk.Count} townsfolk keep watch (they run, never fight).");
        }

        private void Watch(Agent a)
        {
            try
            {
                if (_hostile != null && a.Team != _hostile) a.SetTeam(_hostile, true);
                SotorStealthRules.MakeWatcher(a);
                _rules?.AddWatcher(a);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: {a.Name} could not keep watch ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool OnNavMesh(Vec3 p)
        {
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            return r.IsValid();
        }

        private static MBActionSet? _guardSet;

        private int PostGuards(int room)
        {
            if (room <= 0) return 0;
            CultureObject culture = _settlement?.Culture ?? _settlement?.OwnerClan?.Culture;
            CharacterObject basic = culture?.BasicTroop;
            List<CharacterObject> troops = basic != null
                ? CharacterHelper.GetTroopTree(basic, 2f, 3f).Where(t => t != null && !t.IsRanged).ToList()
                : new List<CharacterObject>();
            if (troops.Count == 0 && basic != null) troops.Add(basic);
            if (troops.Count == 0) return 0;

            var areas = new List<AreaMarker>();
            foreach (string tag in new[] { "alley_marker", "workshop_area_marker" })
                foreach (GameEntity e in Mission.Scene.FindEntitiesWithTag(tag))
                {
                    AreaMarker m = e?.GetFirstScriptOfType<AreaMarker>();
                    if (m != null) areas.Add(m);
                }
            var spots = new List<GameEntity>();
            spots.AddRange(Mission.Scene.FindEntitiesWithTag("npc_common"));
            spots.AddRange(Mission.Scene.FindEntitiesWithTag("npc_wait"));
            Vec3 you = Agent.Main?.Position ?? Vec3.Zero;
            float spacing = _settlement != null && _settlement.IsCastle ? CastleSpacing : TownSpacing;
            var kept = new List<(Vec3 At, Vec2 Face)>();
            foreach (GameEntity e in spots.OrderBy(_ => MBRandom.RandomFloat))
            {
                if (e == null) continue;
                Vec3 at = e.GlobalPosition;
                if (at.Distance(you) <= AwayFromYou || !OnNavMesh(at)) continue;
                if (areas.Any(m => m.IsPositionInRange(at))) continue;
                if (Mission.Agents.Any(x => x != null && x.IsActive() && x.Position.Distance(at) < 2f)) continue;
                if (kept.Any(k => k.At.Distance(at) < spacing)) continue;
                Vec2 fw = e.GetGlobalFrame().rotation.f.AsVec2;
                kept.Add((at, fw.LengthSquared > 0.01f ? fw.Normalized() : Vec2.Forward));
                if (kept.Count >= Math.Min(room, MostGuards)) break;
            }
            int standing = (int)(kept.Count * StandingShare), made = 0;
            for (int i = 0; i < kept.Count; i++)
            {
                var (at, face) = kept[i];
                CharacterObject troop = troops[MBRandom.RandomInt(troops.Count)];
                try
                {
                    Agent a = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(troop))
                        .Team(_hostile).InitialPosition(at + new Vec3(0f, 0f, 0.3f)).InitialDirection(face)
                        .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
                    if (a == null) continue;
                    a.FadeIn();
                    AgentNavigator nav = a.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator();
                    if (nav != null)
                    {
                        nav.AddBehaviorGroup<DailyBehaviorGroup>();
                        nav.AddBehaviorGroup<InterruptingBehaviorGroup>();
                        nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
                        Vec3[] route;
                        if (i < standing || kept.Count < 2) route = new[] { at };
                        else
                        {

                            var others = kept.Where((k, j) => j != i).OrderBy(_ => MBRandom.RandomFloat).Take(2).Select(k => k.At);
                            route = new[] { at }.Concat(others).ToArray();
                        }
                        nav.GetBehaviorGroup<DailyBehaviorGroup>().AddBehavior<SotorRouteBehavior>().SetRoute(route, false, route.Length == 1 ? face : (Vec2?)null);
                    }
                    if (_guardSet == null) _guardSet = MBGlobals.GetActionSet("as_human_hideout_bandit");
                    AnimationSystemData anim = a.Monster.FillAnimationSystemData(_guardSet.Value, troop.GetStepSize(), false);
                    a.SetActionSet(ref anim);
                    Watch(a);
                    made++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"{Where}: a guard could not be posted ({ex.GetType().Name}): {ex.Message}");
                }
            }
            return made;
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (!_started || affectedAgent == null || !affectedAgent.IsMainAgent || _playerDown) return;
            _playerDown = true;
            _downTimer = 0f;
            SotorLog.Info($"{Where}: you fall in the streets; taken prisoner.");
        }

        private SotorGarrisonCall _call;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (!_started || Mission.MissionEnded) return;
            if (_playerDown)
            {
                _downTimer += dt;
                if (_downTimer < CapturedAfter) return;
                _downTimer = float.MinValue;
                Mission.EndMission();
                return;
            }
            if (SotorKeepInfiltration.FlameNight && _rules?.GeneralAlarm == true && _call == null)
            {
                _call = new SotorGarrisonCall(Mission, Where, SotorGarrisonCall.Streets, _settlement, _hostile, _rules);
                _call.Start();
            }
            _call?.Tick();
        }

        public override InquiryData OnEndMissionRequest(out bool canLeave)
        {
            Agent me = Agent.Main;
            canLeave = _arrived || me == null || !me.IsActive()
                       || _rules == null || !_rules.Fighters.Any(w => w.IsAlarmed() && w.Position.Distance(me.Position) <= NearFight);
            if (!canLeave)
                MBInformationManager.AddQuickInformation(GameTexts.FindText("str_can_not_retreat", null), 0, null, null, "");
            return null;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try
            {

                if (!_playerDown && Campaign.Current.GameMenuManager.NextLocation?.StringId == "lordshall") _arrived = true;
                RelockHall();
                Campaign.Current.GameMenuManager.NextLocation = null;
                Campaign.Current.GameMenuManager.PreviousLocation = null;
                SotorKeepInfiltrationBehavior.Launching = false;

                bool rousedHere = !_playerDown && _rules?.GeneralAlarm == true && !SotorKeepInfiltration.ChargedStreets;
                if (rousedHere) SotorKeepInfiltration.ChargedStreets = true;
                if (_playerDown)
                {

                    if (!(SotorKeepInfiltration.FlameNight && SotorServantFlame.LostTheNight(_settlement, "the streets")))
                        SotorKeepInfiltration.Caught(_settlement, false);
                }
                else
                {
                    if (rousedHere && _settlement?.MapFaction != null)
                        TaleWorlds.CampaignSystem.Actions.ChangeCrimeRatingAction.Apply(_settlement.MapFaction, SotorKeepInfiltration.CrimeRousedStreets, true);
                    if (_arrived)
                    {
                        SotorKeepInfiltration.StartRoused = _rules?.GeneralAlarm == true;
                        SotorBloodEndFlow.OpenAfterThisMission(() => SotorKeepInfiltration.Open(), "the keep");
                    }
                }
                SotorLog.Info($"{Where}: done ({(_playerDown ? "you were caught" : _arrived ? "into the keep" : "you slipped away")}, the alarm {(_rules?.GeneralAlarm == true ? "raised" : "never raised")}{(rousedHere ? ", +20 crime" : "")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the streets' end failed ({ex.GetType().Name}): {ex.Message}");
            }
            if (Current == this) Current = null;
        }
    }

    [ViewCreatorModule]
    public class SotorKeepApproachViewCreator
    {
        [ViewMethod(SotorKeepApproach.MissionName)]
        public static MissionView[] OpenStreets(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(SandBoxViewCreator.CreateMissionAgentAlarmStateView(mission));
            list.Add(new SotorSpottedCounterView());

            list.Add(SandBoxViewCreator.CreateMissionNameMarkerUIHandler(mission));
            return list.ToArray();
        }
    }
}
