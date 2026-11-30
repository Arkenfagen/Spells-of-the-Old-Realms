using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions;
using SandBox.Missions.AgentBehaviors;
using SandBox.Missions.MissionLogics;
using SandBox.View;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorKeepInfiltration : MissionLogic
    {
        internal const string MissionName = "SotorKeepInfiltration";
        private const string Where = "Keep infiltration";
        private const int HitGuards = 5;
        private const float CapturedAfter = 3f, NearFight = 25f;

        internal static bool FlameNight;

        internal static Hero NightTarget => FlameNight ? SotorServantFlame.Find() : SotorRoyalCourtship.HitTarget;

        internal static bool SetNames() => FlameNight ? SotorServantFlame.SetNames() : SotorRoyalCourtship.SetNames();

        private readonly bool _flame;
        private readonly int _guardsWanted;
        private bool _armDue, _armed, _staffGiven;

        internal static SotorKeepInfiltration Current;

        internal static bool StartRoused;

        private readonly Settlement _settlement;
        private readonly Location _hall;
        private readonly Hero _target;
        private SotorStealthRules _rules;
        private Team _hostile;
        private Agent _targetAgent;
        private bool _targetDown, _playerDown, _started, _exitFound;
        private float _downTimer;
        private readonly List<Agent> _spawnedGuards = new List<Agent>();
        private SotorGarrisonCall _call;

        internal static bool InMission(Mission m) => Current != null && m != null && ReferenceEquals(Current.Mission, m);

        internal static bool SpellsOn(Mission m) => InMission(m);

        internal static bool SparesHero(BasicCharacterObject c) =>
            c != null && c.IsHero && !c.IsPlayerCharacter && Current != null && InMission(Mission.Current);

        internal static bool HoldsCasting(Agent a)
        {
            var k = Current;
            if (k == null || a == null || !k._flame || a != k._targetAgent) return false;
            Mission m = Mission.Current;
            if (m == null || !ReferenceEquals(k.Mission, m)) return false;
            if (m.Mode == MissionMode.CutScene) return true;
            if (a.Team == null || m.PlayerTeam == null || !a.Team.IsEnemyOf(m.PlayerTeam)) return true;
            return !(k._rules?.GeneralAlarm == true || a.IsAlarmed());
        }

        public static bool CanOpen()
        {
            Hero t = SotorRoyalCourtship.HitTarget;
            Settlement s = Settlement.CurrentSettlement;

            return t != null && t.IsAlive && t.DeathMark == KillCharacterAction.KillCharacterActionDetail.None
                   && s != null && s.IsFortification && s == SotorRoyalCourtship.HitSettlement
                   && LocationComplex.Current?.GetLocationWithId("lordshall") != null;
        }

        public static void Open()
        {
            Settlement s = Settlement.CurrentSettlement;
            Hero target = NightTarget;
            Location hall = LocationComplex.Current?.GetLocationWithId("lordshall");
            if (s == null || target == null || hall == null)
            {
                SotorLog.Warn($"{Where}: cannot open (settlement {s?.Name}, target {target?.Name}, hall {(hall != null)}).");
                return;
            }
            int wall = s.Town?.GetWallLevel() ?? 1;
            string scene = hall.GetSceneName(wall);
            string levels = Campaign.Current.Models.LocationModel.GetCivilianUpgradeLevelTag(wall);
            CampaignBehaviors.SotorKeepInfiltrationBehavior.PrepareHall(hall, target);
            CampaignBehaviors.SotorKeepInfiltrationBehavior.Launching = true;
            Campaign.Current.GameMenuManager.NextLocation = hall;
            Campaign.Current.GameMenuManager.PreviousLocation = LocationComplex.Current.GetLocationWithId("center");
            SotorLog.Info($"{Where}: into {s.Name}'s lord's hall ({scene}, {levels}) for {target.Name}.");
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(scene, levels, true, DecalAtlasGroup.All);
            rec.DisableCorpseFadeOut = true;
            MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new LeaveMissionLogic(),
                new SandBoxMissionHandler(),
                new BattleAgentLogic(),
                new MissionAgentLookHandler(),
                new MissionAgentHandler(),
                new StealthAreaMissionLogic(),
                new MissionLocationLogic(hall),
                new HeroSkillHandler(),
                new AgentHumanAILogic(),
                new MissionConversationLogic(),
                new MissionFacialAnimationHandler(),
                new LocationItemSpawnHandler(),
                new CorpseDraggingMissionLogic(),
                new VisualTrackerMissionBehavior(),
                new EquipmentControllerLeaveLogic(),
                new BattleSurgeonLogic(),
                new StealthPatrolPointMissionLogic(),
                new SotorStealthRules(Where),
                new SotorKeepInfiltration(s, hall, target),
            }.ToArray(), true, true);
        }

        public SotorKeepInfiltration(Settlement settlement, Location hall, Hero target)
        {
            _settlement = settlement;
            _hall = hall;
            _target = target;
            _flame = FlameNight && target != null && target.StringId == SotorServantFlame.Id;
            _guardsWanted = _flame ? SotorServantFlame.HallGuards : HitGuards;
            Current = this;
        }

        public override void OnCreated()
        {
            base.OnCreated();
            Mission.DoesMissionRequireCivilianEquipment = false;
            try { if (CampaignMission.Current != null) CampaignMission.Current.Location = _hall; } catch { }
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
                SandBoxHelpers.MissionHelper.SpawnPlayer(civilianEquipment: false, noHorses: true);
                handler?.SpawnLocationCharacters();
                Mission.AllowAiTicking = true;
                CampaignBehaviors.SotorKeepInfiltrationBehavior.Launching = false;

                try { Agent.Main?.UpdateSpawnEquipmentAndRefreshVisuals(Hero.MainHero.StealthEquipment); }
                catch (Exception ex) { SotorLog.Warn($"{Where}: your stealth gear was not put on ({ex.GetType().Name}): {ex.Message}"); }

                if (handler?.TownPassageProps != null)
                    foreach (UsableMachine door in handler.TownPassageProps)
                    {
                        if (door is SandBox.Objects.Usables.Passage p && p.ToLocation?.StringId == "center") { _exitFound = true; continue; }
                        try { door.Deactivate(); } catch { }
                    }
                _rules = Mission.GetMissionBehavior<SotorStealthRules>();
                if (_rules != null) _rules.OnGeneralAlarm += OnAlarm;
                SetUpKeep();
                _started = true;
                SetNames();

                if (StartRoused)
                {
                    StartRoused = false;
                    _rules?.RaiseAlarmNow();
                }
            }
            catch (Exception ex)
            {
                SotorLog.Error($"{Where}: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void SetUpKeep()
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
            int lords = 0, guards = 0, out_ = 0, trimmed = 0, folk = 0;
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
                    if (h != _target && CampaignBehaviors.SotorKeepInfiltrationBehavior.KeptOut(h))
                    {

                        try { if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(false); } catch { }
                        try { a.FadeOut(true, false); } catch { }
                        out_++;
                        continue;
                    }
                    if (h == _target) _targetAgent = a;
                    Watch(a);
                    lords++;
                }
                else if (IsGuard(c))
                {
                    ownGuards.Add(a);
                }
                else townsfolk.Add(a);
            }

            foreach (Agent t in townsfolk) if (_rules != null && _rules.AddTownsfolk(t, _hostile)) folk++;

            while (ownGuards.Count > _guardsWanted)
            {
                Agent extra = ownGuards[MBRandom.RandomInt(ownGuards.Count)];
                ownGuards.Remove(extra);
                try { if (extra.CurrentlyUsedGameObject != null) extra.StopUsingGameObject(false); } catch { }
                try { extra.FadeOut(true, false); } catch { }
                trimmed++;
            }
            foreach (Agent g in ownGuards)
            {
                Watch(g);
                guards++;
            }

            if (_targetAgent == null && !(_flame && _target.IsPrisoner)) _targetAgent = PlaceTarget();

            List<CharacterObject> garrison = _flame ? GarrisonPool() : null;
            int want = _guardsWanted;
            int padded = _flame ? PadGarrison(garrison, want - guards) : 0;
            int added = TopUpGuards(want - guards, garrison);
            SotorLog.Info($"{Where}: {lords} lord(s) in the hall{(out_ > 0 ? $" ({out_} kept out)" : "")}, {guards} guard(s) of its own{(trimmed > 0 ? $" ({trimmed} more sent away)" : "")} and {added} added"
                          + $"{(padded > 0 ? $" ({padded} of them its culture's, the garrison being short)" : "")}; {folk} of {townsfolk.Count} townsfolk keep watch; the target {(_targetAgent != null ? "here" : "MISSING")}.");
        }

        private static bool IsGuard(CharacterObject c) =>
            c.Occupation == Occupation.Soldier || c.Occupation == Occupation.Guard || c.Occupation == Occupation.PrisonGuard;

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

        private Agent PlaceTarget()
        {
            if (_target?.CharacterObject == null || !_target.IsAlive) return null;
            try
            {
                Vec3 at = SpotFor(new[] { "sp_throne", "sp_notable", "sp_lord", "sp_npc", "npc_common" }, out Vec2 face);

                var build = new AgentBuildData(new SimpleAgentOrigin(_target.CharacterObject))
                    .Team(_hostile).InitialPosition(at + new Vec3(0f, 0f, 0.3f)).InitialDirection(face)
                    .NoHorses(true).CivilianEquipment(true).Controller(AgentControllerType.AI);
                Clan house = _flame ? _settlement?.OwnerClan : null;
                if (house != null) build.ClothingColor1(house.Color).ClothingColor2(house.Color2);
                Agent a = Mission.SpawnAgent(build);
                if (a == null) return null;
                a.FadeIn();
                Watch(a);
                if (_flame) SotorServantFlame.MarkMet();
                SotorLog.Info($"{Where}: {_target.Name} placed in the hall ({at.x:0.0}, {at.y:0.0}).");
                return a;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the target could not be placed ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private Vec3 SpotFor(string[] tags, out Vec2 face)
        {
            face = Vec2.Forward;
            var all = new List<GameEntity>();
            Mission.Scene.GetEntities(ref all);
            foreach (string tag in tags)
            {
                foreach (GameEntity e in all)
                {
                    if (e == null || !SotorTownMassacre.MarkerNames(e).Any(n => n == tag || n.StartsWith(tag + "_", StringComparison.Ordinal))) continue;
                    MatrixFrame f = e.GetGlobalFrame();
                    if (!OnNavMesh(f.origin)) continue;
                    Vec2 fw = f.rotation.f.AsVec2;
                    face = fw.LengthSquared > 0.01f ? fw.Normalized() : Vec2.Forward;
                    return f.origin;
                }
            }
            Agent me = Agent.Main;
            return me != null ? me.Position + new Vec3(3f, 0f, 0f) : Vec3.Zero;
        }

        private bool OnNavMesh(Vec3 p)
        {
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            return r.IsValid();
        }

        private static MBActionSet? _banditSet;

        private List<CharacterObject> GarrisonPool()
        {
            var pool = new List<CharacterObject>();
            try
            {
                var roster = _settlement?.Town?.GarrisonParty?.MemberRoster;
                if (roster == null) return pool;
                foreach (TroopRosterElement e in roster.GetTroopRoster())
                {
                    if (e.Character == null || e.Character.IsHero) continue;
                    int n = e.Number - e.WoundedNumber;
                    for (int i = 0; i < n && pool.Count < 400; i++) pool.Add(e.Character);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the garrison could not be read ({ex.GetType().Name}): {ex.Message}");
            }
            return pool;
        }

        private int PadGarrison(List<CharacterObject> pool, int need)
        {
            if (pool == null) return 0;
            int missing = need - pool.Count;
            if (missing <= 0) return 0;
            try
            {
                CultureObject culture = _settlement?.Culture ?? _settlement?.OwnerClan?.Culture;
                var weighted = new List<(CharacterObject troop, int weight)>();
                if (culture?.BasicTroop != null)
                    foreach (CharacterObject t in CharacterHelper.GetTroopTree(culture.BasicTroop, 2f, 5f))
                        if (t != null && !t.IsHero && weighted.All(w => w.troop != t)) weighted.Add((t, t.Tier >= 5 ? 1 : 3));
                if (culture?.EliteBasicTroop != null)
                    foreach (CharacterObject t in CharacterHelper.GetTroopTree(culture.EliteBasicTroop, 3f, 5f))
                        if (t != null && !t.IsHero && weighted.All(w => w.troop != t)) weighted.Add((t, 1));
                int total = weighted.Sum(w => w.weight);
                if (total <= 0) return 0;
                for (int i = 0; i < missing; i++)
                {
                    int roll = MBRandom.RandomInt(total);
                    foreach (var (troop, weight) in weighted)
                    {
                        if (roll < weight)
                        {
                            pool.Add(troop);
                            break;
                        }
                        roll -= weight;
                    }
                }
                return missing;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the hall could not be padded from its culture ({ex.GetType().Name}): {ex.Message}");
                return 0;
            }
        }

        private int TopUpGuards(int count, List<CharacterObject> garrison = null)
        {
            if (count <= 0) return 0;
            CultureObject culture = _settlement?.Culture ?? _settlement?.OwnerClan?.Culture;
            CharacterObject basic = culture?.BasicTroop;
            List<CharacterObject> troops = basic != null
                ? CharacterHelper.GetTroopTree(basic, 2f, 3f).Where(t => t != null && !t.IsRanged).ToList()
                : new List<CharacterObject>();
            if (troops.Count == 0 && basic != null) troops.Add(basic);
            bool fromGarrison = garrison != null && garrison.Count > 0;
            if (troops.Count == 0 && !fromGarrison) return 0;
            var posts = new List<(Vec3 At, Vec2 Face)>();
            var all = new List<GameEntity>();
            Mission.Scene.GetEntities(ref all);
            foreach (GameEntity e in all)
            {
                if (e == null || !SotorTownMassacre.MarkerNames(e).Any(n => n.IndexOf("guard", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                MatrixFrame f = e.GetGlobalFrame();
                if (!OnNavMesh(f.origin) || posts.Any(p => p.At.Distance(f.origin) < 1.5f)) continue;
                if (Mission.Agents.Any(x => x != null && x.IsActive() && x.Position.Distance(f.origin) < 1.2f)) continue;
                Vec2 fw = f.rotation.f.AsVec2;
                posts.Add((f.origin, fw.LengthSquared > 0.01f ? fw.Normalized() : Vec2.Forward));
            }

            if (posts.Count < count)
            {
                foreach (GameEntity e in all)
                {
                    if (posts.Count >= count) break;
                    if (e == null || !SotorTownMassacre.MarkerNames(e).Any(n => n.StartsWith("sp_npc", StringComparison.Ordinal) || n.StartsWith("npc_", StringComparison.Ordinal)
                                                                                 || n.StartsWith("sp_notable", StringComparison.Ordinal))) continue;
                    MatrixFrame f = e.GetGlobalFrame();
                    if (!OnNavMesh(f.origin) || posts.Any(p => p.At.Distance(f.origin) < 1.5f)) continue;
                    Vec2 fw = f.rotation.f.AsVec2;
                    posts.Add((f.origin, fw.LengthSquared > 0.01f ? fw.Normalized() : Vec2.Forward));
                }
            }

            if (_flame && posts.Count < count && posts.Count > 0)
            {
                var bases = posts.ToList();
                foreach (float r in new[] { 1.6f, 3.0f })
                    foreach (var (baseAt, baseFace) in bases)
                        for (int k = 0; k < 8 && posts.Count < count; k++)
                        {
                            double ang = k * Math.PI / 4.0;
                            Vec3 at = baseAt + new Vec3((float)Math.Cos(ang) * r, (float)Math.Sin(ang) * r, 0f);
                            if (!OnNavMesh(at) || posts.Any(p => p.At.Distance(at) < 1.2f)) continue;
                            if (Mission.Agents.Any(x => x != null && x.IsActive() && x.Position.Distance(at) < 1.0f)) continue;
                            posts.Add((at, baseFace));
                        }
            }
            int made = 0;
            for (int i = 0; i < count && i < posts.Count; i++)
            {
                CharacterObject troop;
                if (fromGarrison)
                {
                    if (garrison.Count == 0) break;
                    int pick = MBRandom.RandomInt(garrison.Count);
                    troop = garrison[pick];
                    garrison.RemoveAt(pick);
                }
                else troop = troops[MBRandom.RandomInt(troops.Count)];
                var (at, face) = posts[i];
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
                        nav.GetBehaviorGroup<DailyBehaviorGroup>().AddBehavior<SotorRouteBehavior>().SetRoute(new[] { at }, false, face);
                    }
                    if (_banditSet == null) _banditSet = MBGlobals.GetActionSet("as_human_hideout_bandit");
                    AnimationSystemData anim = a.Monster.FillAnimationSystemData(_banditSet.Value, troop.GetStepSize(), false);
                    a.SetActionSet(ref anim);
                    Watch(a);
                    _spawnedGuards.Add(a);
                    made++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"{Where}: a guard could not be posted ({ex.GetType().Name}): {ex.Message}");
                }
            }
            return made;
        }

        private void OnAlarm()
        {

            SotorLog.Info($"{Where}: the keep is roused{(_targetDown ? " (the target already down)" : "")}.");
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            base.OnAgentBuild(agent, banner);
            try
            {
                if (_flame && agent != null && agent.Character?.StringId == SotorServantFlame.Id) _armDue = true;
            }
            catch
            {

            }
        }

        private void ArmFlame()
        {
            _armed = true;
            try
            {
                Hero hero = _targetAgent.GetHero();
                float pool = hero != null && hero.GetExtendedInfo() != null ? hero.GetMaxWindsOfMagic() : 0f;

                var extra = new List<string> { SotorNecromanticChampionHelper.AbilityId };
                bool casts = SotorApprenticeCaster.EquipSchool(_targetAgent, SotorLores.LoreOfNecromancy, SpellCastingLevel.Master, extra, pool);
                if (casts) SotorNecromanticChampionHelper.SetPiecesFor(_targetAgent, SotorRogueNecromancer.ChampionPieces);
                if (casts && hero != null && hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
                SotorLog.Info($"{Where}: {_target?.Name} casts Necromancy at Master and her champion at step {SotorRogueNecromancer.ChampionPieces}"
                              + $"{(casts ? "" : " (NOT armed)")}; {pool:0} Winds, held until roused.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: her magic failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (!_started || affectedAgent == null) return;
            if (affectedAgent == _targetAgent && !_targetDown)
            {
                _targetDown = true;
                SetNames();
                if (_flame && (agentState == AgentState.Unconscious || agentState == AgentState.Killed)) Cry();

                if (!_flame) { try { MBInformationManager.AddQuickInformation(SotorText.GetObject("sotor_vp2_ki_target_down")); } catch { } }
                SotorLog.Info($"{Where}: {_target?.Name} is down ({agentState}, by {affectorAgent?.Name?.ToString() ?? "no one"}); "
                              + $"{(_flame ? "yours when the night ends" : "dead when the night ends")}.");
            }
            else if (affectedAgent.IsMainAgent && !_playerDown)
            {
                _playerDown = true;
                _downTimer = 0f;
                SotorLog.Info($"{Where}: you fall; taken prisoner.");
            }
        }

        private void GiveStaff()
        {
            _staffGiven = true;
            try
            {
                Equipment battle = _target?.BattleEquipment;
                if (battle == null) return;
                bool wielded = false;
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                {
                    EquipmentElement e = battle[i];
                    if (e.IsEmpty || e.Item == null || !_targetAgent.Equipment[i].IsEmpty) continue;
                    var weapon = new MissionWeapon(e.Item, e.ItemModifier, null);
                    _targetAgent.EquipWeaponWithNewEntity(i, ref weapon);
                    if (!wielded)
                    {
                        _targetAgent.TryToWieldWeaponInSlot(i, Agent.WeaponWieldActionType.WithAnimation, false);
                        wielded = true;
                    }
                    SotorLog.Info($"{Where}: {_target.Name} is roused and takes up her {e.Item.StringId}.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: her staff could not be given ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Cry()
        {
            try
            {
                CharacterObject who = _target?.CharacterObject;
                if (who == null) return;
                var line = SotorText.GetObject("sotor_servant_flame_taken");
                MBInformationManager.AddQuickInformation(line, 4000, who);
                SotorVoiceActingCompat.Speak(null, who, line.ToString());
            }
            catch
            {

            }
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_armDue && !_armed && _targetAgent != null && _targetAgent.IsActive())
            {
                _armDue = false;
                ArmFlame();
            }
            if (_flame && _armed && !_staffGiven && !_targetDown && _targetAgent != null && _targetAgent.IsActive()
                && (_rules?.GeneralAlarm == true || _targetAgent.IsAlarmed()))
                GiveStaff();

            if (_flame && _started && !_playerDown && _rules?.GeneralAlarm == true && _call == null)
            {
                _call = new SotorGarrisonCall(Mission, Where, SotorGarrisonCall.Hall, _settlement, _hostile, _rules);
                _call.Start();
            }
            if (!_playerDown) _call?.Tick();
            if (!_playerDown) return;
            _downTimer += dt;
            if (_downTimer < CapturedAfter || Mission.MissionEnded) return;
            _downTimer = float.MinValue;
            Mission.EndMission();
        }

        public override InquiryData OnEndMissionRequest(out bool canLeave)
        {
            Agent me = Agent.Main;
            if (me == null || !me.IsActive()) { canLeave = true; return null; }
            if (_exitFound)
            {
                canLeave = false;
                MBInformationManager.AddQuickInformation(SotorText.GetObject("sotor_vp2_ki_by_door"));
                return null;
            }
            canLeave = _rules == null || !_rules.Fighters.Any(w => w.IsAlarmed() && w.Position.Distance(me.Position) <= NearFight);
            if (!canLeave)
                MBInformationManager.AddQuickInformation(GameTexts.FindText("str_can_not_retreat", null), 0, null, null, "");
            return null;
        }

        internal const float CrimeRousedStreets = 20f, CrimeRousedHall = 10f;
        internal static bool ChargedStreets, ChargedHall;
        private const float CrimeCaughtStreets = 50f, CrimeCaughtHall = 150f, InfluenceCaughtStreets = 100f, InfluenceCaughtHall = 200f;
        private const int RelationCaughtStreets = -20, RelationCaughtHall = -60;
        private const float CrimeVictim = 70f, InfluenceVictim = 200f;

        internal static void Caught(Settlement settlement, bool hall)
        {
            if (settlement?.MapFaction != null) ChangeCrimeRatingAction.Apply(settlement.MapFaction, hall ? CrimeCaughtHall : CrimeCaughtStreets, true);
            if (settlement?.Owner != null && settlement.Owner != Hero.MainHero)
                ChangeRelationAction.ApplyPlayerRelation(settlement.Owner, hall ? RelationCaughtHall : RelationCaughtStreets, true, true);
            try { ChangeClanInfluenceAction.Apply(Clan.PlayerClan, -(hall ? InfluenceCaughtHall : InfluenceCaughtStreets)); } catch { }
            Campaign.Current.GameMenuManager.SetNextMenu("menu_captivity_castle_taken_prisoner");
        }

        private static void VictimPenalties(Hero victim)
        {
            try
            {
                IFaction realm = victim?.MapFaction;
                if (realm == null) return;
                ChangeCrimeRatingAction.Apply(realm, CrimeVictim, true);
                ChangeClanInfluenceAction.Apply(Clan.PlayerClan, -InfluenceVictim);
                if (realm is Kingdom kingdom && realm != Hero.MainHero.MapFaction)
                    foreach (Clan c in kingdom.Clans)
                    {
                        if (c == null || c.IsEliminated || c.IsUnderMercenaryService || c.Leader == null) continue;
#if BL13 || BL14
                        int change = Campaign.Current.Models.ExecutionRelationModel.GetRelationChangeForExecutingHero(victim, c.Leader, out bool _);
#else

                        int change = TaleWorlds.CampaignSystem.CampaignBehaviors.ExecutionCampaignBehavior.GetBloodFeudStartRelationPenaltyToOtherClan(victim, c);
#endif
                        if (change != 0) ChangeRelationAction.ApplyRelationChangeBetweenHeroes(Hero.MainHero, c.Leader, change, false);
                    }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the murder's penalties failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try
            {

                bool byDoor = !_playerDown && Campaign.Current.GameMenuManager.NextLocation?.StringId == "center";
                Campaign.Current.GameMenuManager.NextLocation = null;
                Campaign.Current.GameMenuManager.PreviousLocation = null;
                CampaignBehaviors.SotorKeepInfiltrationBehavior.Launching = false;
                if (byDoor)
                {
                    SotorKeepApproach.StartRoused = _rules?.GeneralAlarm == true;
                    SotorBloodEndFlow.OpenAfterThisMission(() => SotorKeepApproach.Open(true), "the streets");
                }

                bool killed = false;
                if (_flame)
                {
                    if (_targetDown && !_playerDown && _target != null && _target.IsAlive) SotorServantFlame.Take("the keep's night");
                }
                else if (_targetDown && _target != null && _target.IsAlive)
                {

                    killed = CampaignBehaviors.SotorDeath.Murder(_target, null, true, Where);
                    SotorLog.Info($"{Where}: {_target.Name} {(killed ? "is dead, murdered by no one named" : "dies when his party's battle ends")}.");
                }
                if (!_flame && _targetDown && _target != null && !_target.IsAlive) SotorRoyalCourtship.OnTargetKilled(_target);
                float crime = 0f;

                bool died = _flame && _playerDown && SotorServantFlame.LostTheNight(_settlement, "the hall");
                if (_playerDown && !died)
                {
                    Caught(_settlement, true);
                    if (!_flame && (killed || (_targetDown && _target != null && !_target.IsAlive))) VictimPenalties(_target);
                }
                else if (!_playerDown && _rules?.GeneralAlarm == true && !ChargedHall && _settlement?.MapFaction != null)
                {
                    ChargedHall = true;
                    crime = CrimeRousedHall;
                    ChangeCrimeRatingAction.Apply(_settlement.MapFaction, crime, true);
                }
                SotorLog.Info($"{Where}: crime {(died ? "none (a lich's death)" : _playerDown ? "of the caught" : crime > 0f ? $"+{crime:0} (the hall roused by you)" : "none")}.");
                SotorLog.Info($"{Where}: done (target {(_targetDown ? "down" : "standing")}, the alarm {(_rules?.GeneralAlarm == true ? "raised" : "never raised")}, you {(died ? "dead, to the pool" : _playerDown ? "caught" : "out")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{Where}: the night's end failed ({ex.GetType().Name}): {ex.Message}");
            }
            if (_rules != null) _rules.OnGeneralAlarm -= OnAlarm;
            if (Current == this) Current = null;
        }
    }

    [ViewCreatorModule]
    public class SotorKeepInfiltrationViewCreator
    {
        [ViewMethod(SotorKeepInfiltration.MissionName)]
        public static MissionView[] OpenKeep(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(SandBoxViewCreator.CreateMissionAgentAlarmStateView(mission));
            list.Add(new SotorSpottedCounterView());

            list.Add(SandBoxViewCreator.CreateMissionNameMarkerUIHandler(mission));
            return list.ToArray();
        }
    }
}
