using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SandBox;
using SandBox.CampaignBehaviors;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions;
using SandBox.Missions.AgentBehaviors;
using SandBox.Missions.MissionLogics;
using SandBox.Missions.MissionLogics.Towns;
using SandBox.View;
using SandBox.View.Missions;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.MountAndBlade.View.MissionViews.Sound;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorPrisonBreakExtras : MissionLogic
    {
        internal static SotorPrisonBreakExtras Current { get; private set; }

        private static readonly FieldInfo FirstPhaseField = typeof(PrisonBreakMissionController).GetField("_isFirstPhase", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo PrisonerAgentField = typeof(PrisonBreakMissionController).GetField("_prisonerAgent", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo GuardsField = typeof(PrisonBreakMissionController).GetField("_aliveGuardAgents", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        private readonly PrisonMap _map;
        private PrisonBreakMissionController _native;
        private MissionConversationLogic _talk;
        private float _timer;

        internal SotorPrisonBreakExtras(PrisonMap map)
        {
            _map = map ?? PrisonMap.Find(SotorPrisonBreak.QuestMap) ?? PrisonMap.All[0];
            Current = this;
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private void NoFailCounter()
        {
            try
            {
                var fc = Mission.GetMissionBehavior<SandBox.Missions.StealthFailCounterMissionLogic>();
                if (fc == null) return;
                fc.FailCounterSeconds = 1e9f;
                SotorLog.Info("Prison break (full): no spotted countdown (native's fail counter pushed out of reach).");
            }
            catch (Exception ex) { SotorLog.Warn($"Prison break (full): the fail counter could not be changed ({ex.GetType().Name}): {ex.Message}"); }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            _native = Mission.GetMissionBehavior<PrisonBreakMissionController>();
            _talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            NoFailCounter();
            HerOwnArms();
            try
            {

                if (_talk != null) foreach (Agent a in Mission.Agents) if (a != null && !a.IsMainAgent) Uninteractable(_talk).Add(a);
                StartDoorSounds();
                PlaceExtraPosts();
                if (!SotorBloodPath.Flag(SotorBloodEnd.KBriefed) && SpawnCountess()) _briefing = true;
                SotorLog.Info($"Prison break (full): native's mission and ours on top; {(_briefing ? "the Countess at the door" : "straight in")}; "
                              + $"{Mission.Agents.Count(a => a != null && a.IsActive() && a.IsHuman && Mission.PlayerEnemyTeam != null && a.Team == Mission.PlayerEnemyTeam)} guards.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break (full): our start failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            base.OnAgentBuild(agent, banner);
            if (agent != null && !agent.IsMainAgent && agent.IsHuman) NoTalk(agent);
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            StopDoorSounds();
            try { if (_spouse != null) SotorKnockDown.Up(_spouse); } catch { }
            if (Current == this) Current = null;
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            _timer += dt;
            try
            {
                _bats?.Tick(dt);
                TickDoorSounds();
                if (_briefing) TickBriefing();
                TickMist();
                if (_herTalkOpen && !Talking) AfterHerTalk();
                if (!_freed && FirstPhaseField != null && _native != null && !(bool)FirstPhaseField.GetValue(_native)) Freed();
                else if (_squadAsked) { _squadAsked = false; SpawnDoorSquad(); }
                if (_door.Count > 0) TickDoorSquad();
                if (_spouseDown) TickHerRise();
                else if (_spouseFalls) KnockHerDown();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break (full): a tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void PlaceExtraPosts()
        {
            if (_map?.ExtraPosts == null || _native == null) return;
            int n = 0;
            foreach (var (at, facing) in _map.ExtraPosts)
            {
                try
                {
                    Agent g = SpawnNative(SotorPrisonGuardSwap.NextKind(), at, facing, LocationCharacter.CharacterRelations.Enemy, true, false);
                    if (g == null) continue;
                    g.SetAgentFlags(g.GetAgentFlags() | (AgentFlag)0x10000);
                    NoTalk(g);
                    if (GuardsField?.GetValue(_native) is List<Agent> guards && !guards.Contains(g)) guards.Add(g);
                    n++;
                }
                catch (Exception ex) { SotorLog.Warn($"Prison break (full): a post's guard failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            SotorLog.Info($"Prison break (full): {n} more guards at the old prison's posts on the way down (native's 8 + {n}).");
        }

        private void HerOwnArms()
        {
            try
            {
                Agent her = _native != null ? PrisonerAgentField?.GetValue(_native) as Agent : null;
                Hero h = SotorNativePrisonBreak.Prisoner;
                if (her == null || h?.BattleEquipment == null) return;
                int n = 0;
                for (int i = 0; i < 4; i++)
                {
                    EquipmentElement el = h.BattleEquipment[(EquipmentIndex)i];
                    if (el.IsEmpty || el.Item == null) continue;
                    MissionWeapon w = new MissionWeapon(el.Item, el.ItemModifier, h.ClanBanner);
                    her.EquipWeaponWithNewEntity((EquipmentIndex)i, ref w);
                    her.SpawnEquipment.AddEquipmentToSlotWithoutAgent((EquipmentIndex)i, el);
                    n++;
                }
                SotorLog.Info($"Prison break (full): {h.Name} {(n > 0 ? $"has her own arms ({n} weapon slot(s) from her battle kit)" : "has no weapons of her own; native's stays")}.");
            }
            catch (Exception ex) { SotorLog.Warn($"Prison break (full): her own arms failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static readonly MethodInfo SpawnPhase2M = typeof(PrisonBreakMissionController).GetMethod("SpawnPhase2Guards", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo DoorPermissionM = typeof(PrisonBreakMissionController).GetMethod("UpdateDoorPermission", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo FollowStateM = typeof(PrisonBreakMissionController).GetMethod("SwitchPrisonerFollowingState", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo Phase2M = typeof(PrisonBreakMissionController).GetMethod("SwitchToPhase2", BindingFlags.NonPublic | BindingFlags.Instance);
        private bool _herTalkOpen, _freeAfterTalk;
        private Agent _herInTalk;

        internal static Agent HerTalkAgent => Current?._herTalkOpen == true ? Current._herInTalk : null;
        internal static void FreeHer() { if (Current != null) Current._freeAfterTalk = true; }

        internal bool OnPrisonerE(PrisonBreakMissionController c, Agent user, Agent agent)
        {
            if (!SotorNativePrisonBreak.GuardsAreTheElders || user == null || !user.IsMainAgent || _talk == null || c != _native) return true;
            Agent her = PrisonerAgentField?.GetValue(c) as Agent;
            if (agent == null || agent != her || FirstPhaseField == null || !(bool)FirstPhaseField.GetValue(c)) return true;
            if (GuardsField?.GetValue(c) is List<Agent> guards && guards.Any(x => x != null && x.IsActive() && x.IsAlarmed())) return true;
            if (Talking) return false;
            _herInTalk = her;
            _herTalkOpen = true;
            Uninteractable(_talk).Remove(her);
            _talk.StartConversation(her, false);
            SotorLog.Info("Prison break (full): you find her; her talk (not native's banner).");
            return false;
        }

        private void AfterHerTalk()
        {
            _herTalkOpen = false;
            NoTalk(_herInTalk);
            if (!_freeAfterTalk) return;
            _freeAfterTalk = false;
            FreeHerNow();
        }

        private void FreeHerNow()
        {
            PrisonBreakMissionController c = _native;
            Agent her = c != null ? PrisonerAgentField?.GetValue(c) as Agent : null;
            if (c == null || her == null || !(bool)FirstPhaseField.GetValue(c)) return;
            try
            {

                Step("capping native's reinforcements", () => CapReinforcements(c));
                Step("native's reinforcements (SpawnPhase2Guards)", () => SpawnPhase2M.Invoke(c, null));
                FirstPhaseField.SetValue(c, false);
                MBInformationManager.AddQuickInformation(new TextObject("{=S3MaaRQH}Guards know that something is up, be ready to fight!"));
                her.SetTeam(Mission.PlayerTeam, true);
                DailyBehaviorGroup daily = her.GetComponent<CampaignAgentComponent>().AgentNavigator.GetBehaviorGroup<DailyBehaviorGroup>();
                FollowAgentBehavior follow = daily.AddBehavior<FollowAgentBehavior>();
                daily.SetScriptedBehavior<FollowAgentBehavior>();
                follow.SetTargetAgent(Agent.Main);
                her.SetAgentFlags(her.GetAgentFlags() & ~(AgentFlag)0x10000);
                her.WieldNextWeapon((Agent.HandIndex)0, (Agent.WeaponWieldActionType)0);
                if (GuardsField.GetValue(c) is List<Agent> guards)
                    foreach (Agent g in guards)
                    {
                        AlarmedBehaviorGroup grp = g?.GetComponent<CampaignAgentComponent>()?.AgentNavigator?.GetBehaviorGroup<AlarmedBehaviorGroup>();
                        if (grp == null) continue;
                        WorldPosition at = g.GetWorldPosition();
                        grp.AddAlarmFactor(2f, in at);
                        g.SetAlarmState((Agent.AIStateFlag)2);
                    }
                Step("native's door permission", () => DoorPermissionM.Invoke(c, null));
                Step("native's follow state", () => FollowStateM.Invoke(c, new object[] { false }));
                SotorLog.Info("Prison break (full): she is free and follows you (native's phase 2, her own words instead of its banner).");
            }
            catch (Exception ex)
            {
                Exception real = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                SotorLog.Warn($"Prison break (full): freeing her our way failed ({real.GetType().Name}): {real.Message} at {Top(real)}; native's own switch instead.");
                try { if ((bool)FirstPhaseField.GetValue(c)) { Phase2M?.Invoke(c, null); FollowStateM?.Invoke(c, new object[] { false }); } } catch { }
            }
        }

        private static readonly FieldInfo KilledFirstField = typeof(PrisonBreakMissionController).GetField("_killedGuardsInTheFirstPhase", BindingFlags.NonPublic | BindingFlags.Instance);

        private void CapReinforcements(PrisonBreakMissionController c)
        {
            if (!(KilledFirstField?.GetValue(c) is List<CharacterObject> killed)) return;
            int points = 0;
            try { points = Mission.Scene.FindEntitiesWithTag("prison_break_reinforcement_point").Count(); } catch { }
            if (points <= 0) points = 8;
            if (killed.Count <= points) { SotorLog.Info($"Prison break (full): {killed.Count} reinforcement(s) for {points} point(s)."); return; }
            SotorLog.Info($"Prison break (full): {killed.Count} guards fell before she was freed; native sends {points}, one per reinforcement point.");
            killed.RemoveRange(points, killed.Count - points);
        }

        private static void Step(string what, Action act)
        {
            try { act(); }
            catch (Exception ex)
            {
                Exception real = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                SotorLog.Warn($"Prison break (full): {what} failed ({real.GetType().Name}): {real.Message} at {Top(real)}; the rest goes on.");
            }
        }

        private static string Top(Exception e)
        {
            string st = e?.StackTrace ?? "";
            var lines = st.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(3);
            return string.Join(" | ", lines);
        }

        private Agent SpawnNative(CharacterObject who, Vec3 at, Vec2 facing, LocationCharacter.CharacterRelations relation, bool fighter, bool civilian)
        {
            MissionAgentHandler handler = Mission.GetMissionBehavior<MissionAgentHandler>();
            if (handler == null || who == null) return null;
            AgentData data = new AgentData(new SimpleAgentOrigin(who)).NoHorses(true);
            if (who.IsHero) data = data.Age((int)who.Age);
            LocationCharacter.AddBehaviorsDelegate add = fighter ? new LocationCharacter.AddBehaviorsDelegate(AddFighterBehaviors)
                                                                 : new LocationCharacter.AddBehaviorsDelegate(a => { });

            string actionSet = ActionSetCode.GenerateActionSetNameWithSuffix(data.AgentMonster, data.AgentIsFemale, fighter ? "_guard" : "_villager");
            var lc = new LocationCharacter(data, add, "", true, relation, actionSet, civilian, false, null, false, false, true, null, false);
            Vec2 f = facing.LengthSquared > 0.01f ? facing.Normalized() : Vec2.Forward;
            Mat3 rot = Mat3.Identity;
            rot.f = new Vec3(f.x, f.y, 0f);
            rot.OrthonormalizeAccordingToForwardAndKeepUpAsZAxis();
            return handler.SpawnWanderingAgentWithInitialFrame(lc, new MatrixFrame(rot, at), default(WeakGameEntity), true, false);
        }

        private static void AddFighterBehaviors(IAgent agent)
        {
            try
            {
                AgentNavigator nav = ((Agent)agent).GetComponent<CampaignAgentComponent>()?.AgentNavigator;
                if (nav == null) return;
                nav.AddBehaviorGroup<DailyBehaviorGroup>();
                nav.AddBehaviorGroup<InterruptingBehaviorGroup>();
                AlarmedBehaviorGroup alarmed = nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
                alarmed.AddBehavior<CautiousBehavior>();
                alarmed.AddBehavior<FightBehavior>();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break (full): a door guard's behaviors failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void NoTalk(Agent a) { if (a != null && _talk != null) Uninteractable(_talk).Add(a); }

        private bool Sees(Vec3 from, Vec3 to)
        {
            try
            {
                if (Mission.Scene.RayCastForClosestEntityOrTerrain(from, to, out float hit, out _, out _, 0.1f, (BodyFlags)79617))
                    return hit >= from.Distance(to) - 0.5f;
                return true;
            }
            catch { return true; }
        }

        private bool OnNavMesh(Vec3 p)
        {
            try
            {
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
                return r.IsValid();
            }
            catch { return false; }
        }

        private Vec2 Inward =>(_map.Start.AsVec2 - _map.Exit.AsVec2).LengthSquared > 0.25f ? (_map.Start.AsVec2 - _map.Exit.AsVec2).Normalized() : Vec2.Forward;

        private const float BriefAfter = 1.2f, CountessBefore = 1.6f, BatsOut = 8f;
        private Agent _countess;
        private SotorBatsExit _bats;
        private bool _briefing, _briefAsked;
        private float _briefFrom;

        internal static Agent Countess => Current?._countess;
        internal static bool Briefing => Current != null && Current._briefing;

        private bool SpawnCountess()
        {
            try
            {
                Hero c = SotorMentorHeroes.Countess();
                Agent me = Agent.Main;
                if (c?.CharacterObject == null || me == null) return false;
                Vec2 look = me.LookDirection.AsVec2;
                Vec2 d = look.LengthSquared > 0.01f ? look.Normalized() : Inward;

                Vec3 at = me.Position;
                foreach (Vec2 dir in new[] { d, new Vec2(-d.y, d.x), new Vec2(d.y, -d.x), -d })
                {
                    Vec3 p = me.Position + new Vec3(dir.x * CountessBefore, dir.y * CountessBefore, 0f);
                    if (OnNavMesh(p)) { at = p; d = dir; break; }
                }
                _countess = SpawnNative(c.CharacterObject, at, -d, LocationCharacter.CharacterRelations.Neutral, false, true);
                if (_countess == null) return false;
                _countess.SetMortalityState(Agent.MortalityState.Invulnerable);
                try { _countess.SetAgentFlags(_countess.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                try { _countess.SetMaximumSpeedLimit(0f, false); } catch { }
                try { _countess.SetLookAgent(me); } catch { }
                _briefFrom = _timer;
                Hush(true);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break (full): the Countess could not be placed at the door ({ex.GetType().Name}): {ex.Message}; straight in.");
                return false;
            }
        }

        private void TickBriefing()
        {
            if (_countess == null || !_countess.IsActive()) { EndBriefing(); return; }
            if (!_briefAsked)
            {
                if (_timer - _briefFrom < BriefAfter) return;
                _briefAsked = true;
                if (_talk != null) Uninteractable(_talk).Remove(_countess);
                _talk?.StartConversation(_countess, false);
                SotorLog.Info("Prison break (full): the Countess speaks at the door.");
                return;
            }
            if (Talking) return;
            if (!SotorBloodPath.Flag(SotorBloodEnd.KBriefed))
            {

                _briefAsked = false;
                _briefFrom = _timer;
                return;
            }

            _bats = new SotorBatsExit(Mission, _countess, "Prison break (full)");
            _bats.Burst();
            Vec2 o = -Inward;
            _bats.FlyTo(_map.Exit + new Vec3(o.x * BatsOut, o.y * BatsOut, 0f));
            _countess = null;
            EndBriefing();
            SotorLog.Info("Prison break (full): her plan heard; she leaves as bats and you go in.");
        }

        private void EndBriefing()
        {
            _briefing = false;
            Hush(false);
        }

        private bool _hushed, _mist;
        private float _mistCheck;

        private void Hush(bool on)
        {
            _hushed = on;
            _mistCheck = 0f;
        }

        private void TickMist()
        {
            if (_timer < _mistCheck) return;
            _mistCheck = _timer + 0.25f;
            Agent me = Agent.Main;
            bool cover = _hushed || (me != null && me.IsActive() && SotorMistFormScript.IsInMist(me));
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || a.IsMainAgent) continue;
                AlarmedBehaviorGroup g = null;
                try { g = a.GetComponent<CampaignAgentComponent>()?.AgentNavigator?.GetBehaviorGroup<AlarmedBehaviorGroup>(); } catch { }
                if (g != null && g.DoNotIncreaseAlarmFactorDueToSeeingOrHearingTheEnemy != cover) g.DoNotIncreaseAlarmFactorDueToSeeingOrHearingTheEnemy = cover;
            }
            if (cover != _mist)
            {
                _mist = cover;
                SotorLog.Info($"Prison break (full): {(cover ? (_hushed ? "unseen (her talk)" : "you are mist; the guards cannot see or hear you") : "you can be seen again")}.");
            }
        }

        private bool _freed, _squadAsked;
        private Agent _spouse;

        internal static Agent SpouseAgent => Current?._spouse;

        private void Freed()
        {
            _freed = true;
            try { _spouse = PrisonerAgentField?.GetValue(_native) as Agent; } catch { }
            NoTalk(_spouse);

            try { _spouse?.SetMortalityState(Agent.MortalityState.Mortal); } catch { }
            _squadAsked = true;
            SotorLog.Info($"Prison break (full): {_spouse?.Name} is freed (native's second phase); the Blood Dragon will hold the door.");
        }

        private const int DoorSquadMen = 3;
        private const float DoorSquadIn = 4f, DoorSquadSpacing = 1.75f, DoorEngage = 15f, DoorTalkReach = 15f;
        private const string ExemplarTroop = "sotor_blood_dragon_elite";
        private static readonly string[] SquadKinds = { "sotor_blood_dragon", "sotor_blood_knight", "sotor_blood_dragon_knight" };
        private readonly List<Agent> _door = new List<Agent>();
        private Agent _exemplar;
        private CharacterObject _exemplarKind;
        private bool _doorTalking, _doorTalked, _doorTalkEnded, _doorHit, _doorEngaged;
        private float _doorTalkSince, _doorCheck;
        private readonly Dictionary<Agent, float> _doorHp = new Dictionary<Agent, float>();

        internal static Agent Exemplar => Current?._exemplar;
        internal static bool DoorTalkOpen => Current != null && Current._doorTalking && !Current._doorTalked;

        internal static void DoorTalkDone()
        {
            var p = Current;
            if (p == null) return;
            p._doorTalked = true;
            p._doorTalkEnded = true;
        }

        private void SpawnDoorSquad()
        {
            try
            {
                Vec2 inward = Inward;
                Vec2 side = new Vec2(-inward.y, inward.x);
                Vec3 center = _map.Exit + new Vec3(inward.x * DoorSquadIn, inward.y * DoorSquadIn, 0f);
                center.z = _map.Start.z;
                _exemplarKind = MBObjectManager.Instance.GetObject<CharacterObject>(ExemplarTroop);
                for (int i = 0; i <= DoorSquadMen; i++)
                {
                    bool leader = i == 0;
                    CharacterObject kind = leader ? _exemplarKind : MBObjectManager.Instance.GetObject<CharacterObject>(SquadKinds[(i - 1) % SquadKinds.Length]);
                    if (kind == null) continue;

                    float lateral = leader ? 0f : (i - 2) * DoorSquadSpacing;
                    float back = leader ? 0f : -1.2f;
                    Vec3 p = center + new Vec3(side.x * lateral + inward.x * back, side.y * lateral + inward.y * back, 0f);

                    for (int k = 0; k < 4 && !OnNavMesh(p); k++) p = Vec3.Lerp(p, center, 0.4f);
                    Agent a = SpawnNative(kind, p, inward, LocationCharacter.CharacterRelations.Neutral, true, false);
                    if (a == null) continue;
                    NoTalk(a);
                    _door.Add(a);
                    if (leader) _exemplar = a;
                }
                SotorLog.Info($"Prison break (full): the Blood Dragon{(_exemplar == null ? " (MISSING: no " + ExemplarTroop + ")" : "")} and "
                              + $"{_door.Count - (_exemplar != null ? 1 : 0)} knights hold the door at ({center.x:0.0}, {center.y:0.0}, {center.z:0.0}), native-spawned, no side yet.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break (full): the door's squad could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickDoorSquad()
        {
            float now = Mission.CurrentTime;
            Agent me = Agent.Main;
            if (_doorTalking)
            {
                if ((_doorTalkEnded || now > _doorTalkSince + 1f) && !Talking)
                {
                    _doorTalking = false;
                    _doorTalked = true;
                    EngageDoor("the talk is over");
                }
                return;
            }
            if (_doorHit) { _doorHit = false; EngageDoor("one of them was struck"); }
            if (now < _doorCheck || me == null || !me.IsActive() || _doorEngaged) return;
            _doorCheck = now + 0.25f;
            if (!_doorTalked && DoorStruck()) { _doorTalked = true; EngageDoor("you struck first"); return; }
            if (!_doorTalked && _exemplar != null && _exemplar.IsActive())
            {

                if (me.Position.Distance(_exemplar.Position) <= DoorTalkReach && !Talking
                    && Sees(_exemplar.Position + new Vec3(0f, 0f, 1.6f), me.Position + new Vec3(0f, 0f, 1.6f)))
                {
                    _doorTalkSince = now;
                    _doorTalking = true;
                    try
                    {
                        if (_talk != null) Uninteractable(_talk).Remove(_exemplar);
                        _talk?.StartConversation(_exemplar, false);
                        SotorLog.Info("Prison break (full): the Blood Dragon at the door speaks to you.");
                    }
                    catch (Exception ex)
                    {
                        _doorTalking = false;
                        _doorTalked = true;
                        SotorLog.Warn($"Prison break (full): the door's talk did not start ({ex.GetType().Name}): {ex.Message}");
                        EngageDoor("no talk");
                    }
                }
                return;
            }
            foreach (Agent a in _door)
            {
                if (a == null || !a.IsActive()) continue;
                bool you = a.Position.Distance(me.Position) <= DoorEngage;
                bool her = _spouse != null && _spouse.IsActive() && a.Position.Distance(_spouse.Position) <= DoorEngage;
                if (!you && !her) continue;
                EngageDoor(you ? "you came near" : "she came near");
                break;
            }
        }

        private void EngageDoor(string why)
        {
            if (_doorEngaged) return;
            _doorEngaged = true;
            Team enemy = Mission.PlayerEnemyTeam;
            List<Agent> guards = null;
            try { guards = GuardsField?.GetValue(_native) as List<Agent>; } catch { }
            Agent me = Agent.Main;
            foreach (Agent a in _door)
            {
                if (a == null || !a.IsActive()) continue;
                try { if (enemy != null) a.SetTeam(enemy, true); } catch { }
                try { a.SetAgentFlags(a.GetAgentFlags() | (AgentFlag)0x10000); } catch { }
                try
                {
                    AlarmedBehaviorGroup g = a.GetComponent<CampaignAgentComponent>()?.AgentNavigator?.GetBehaviorGroup<AlarmedBehaviorGroup>();
                    if (g != null && me != null)
                    {
                        g.DisableCalmDown = true;
                        WorldPosition you = me.GetWorldPosition();
                        g.AddAlarmFactor(2f, in you);
                    }
                    a.SetAlarmState((Agent.AIStateFlag)3);
                }
                catch { }
                if (guards != null && !guards.Contains(a)) guards.Add(a);
            }
            SotorLog.Info($"Prison break (full): the door's squad engages ({why}); on the guard's side: {enemy != null}.");
        }

        private bool DoorStruck()
        {
            foreach (Agent a in _door)
            {
                if (a == null || !a.IsActive()) return true;
                if (!_doorHp.TryGetValue(a, out float most) || a.Health > most) { _doorHp[a] = a.Health; continue; }
                if (a.Health < most - 1f) return true;
            }
            return false;
        }

        private static void BarkLine(BasicCharacterObject who, string id)
        {
            if (who == null) return;
            try
            {
                TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, 2800, who);
                SotorVoiceActingCompat.Speak(null, who as CharacterObject, line.ToString());
                SotorLog.Info($"Prison break (full): the Blood Dragon says \"{line}\" ({id}).");
            }
            catch { }
        }

        private const float RiseAfter = 12f, RiseHealth = 0.5f;
        private bool _spouseFalls, _spouseDown;
        private float _spouseDownAt;

        internal static bool SparesHero(BasicCharacterObject c)
        {
            var p = Current;
            if (p == null || c == null || p._spouse == null || p.Mission == null || !ReferenceEquals(p.Mission, Mission.Current)) return false;
            return c == p._spouse.Character;
        }

        private void KnockHerDown()
        {
            _spouseFalls = false;
            if (_spouse == null || !_spouse.IsActive() || _spouseDown) return;
            _spouseDown = true;
            _spouseDownAt = Mission.CurrentTime;
            try
            {
                _spouse.SetMortalityState(Agent.MortalityState.Invulnerable);
                _spouse.SetAgentFlags(_spouse.GetAgentFlags() & ~AgentFlag.CanAttack);

                try { _spouse.SetMaximumSpeedLimit(0f, false); } catch { }
                SotorKnockDown.Fall(_spouse);
            }
            catch { }
            SotorLog.Info($"Prison break (full): {_spouse.Name} is knocked down (back on her feet in {RiseAfter:0} s).");
        }

        private void TickHerRise()
        {
            if (_spouse == null || !_spouse.IsActive()) { _spouseDown = false; return; }
            float t = Mission.CurrentTime - _spouseDownAt;
            if (t < RiseAfter) { SotorKnockDown.Tick(_spouse, t, RiseAfter); return; }
            _spouseDown = false;
            SotorKnockDown.Up(_spouse);
            try { _spouse.SetMaximumSpeedLimit(-1f, false); } catch { }
            try { _spouse.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
            try
            {
                _spouse.Health = Math.Max(_spouse.Health, _spouse.HealthLimit * RiseHealth);
                _spouse.SetMortalityState(Agent.MortalityState.Mortal);
                _spouse.SetAgentFlags(_spouse.GetAgentFlags() | AgentFlag.CanAttack);
            }
            catch { }
            SotorLog.Info($"Prison break (full): {_spouse.Name} rises again ({_spouse.Health:0} hp).");
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (affectedAgent == null) return;
            if (!_doorEngaged && _door.Contains(affectedAgent)) _doorHit = true;
            if (affectedAgent != _spouse || !_freed) return;
            if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
            if (affectedAgent.Health <= 1.5f && !_spouseDown) _spouseFalls = true;
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (affectedAgent != null && affectedAgent == _exemplar)
            {
                BarkLine(_exemplarKind, "sotor_vp2_pb_exemplar_falls");
                _exemplar = null;
            }
        }

        private static readonly string[] BattleLayers = { "sotor_prison_battle_fight", "sotor_prison_battle_yell" };
        private const float DoorOut = 2.5f, DoorBattleSize = 250f;
        private readonly List<(int id, SoundEvent ev, Vec3 at)> _battle = new List<(int, SoundEvent, Vec3)>();
        private float _battleCheck;

        private void StartDoorSounds()
        {
            try
            {
                Vec2 outward = -Inward;
                Vec3 outside = _map.DoorSound ?? _map.Exit + new Vec3(outward.x * DoorOut, outward.y * DoorOut, 1.5f);
                int i = 0;
                foreach (string path in BattleLayers)
                {
                    int id = SoundEvent.GetEventIdFromString(path);
                    if (id < 0) continue;
                    _battle.Add((id, null, outside + new Vec3(-outward.y * (i - 1) * 1.5f, outward.x * (i - 1) * 1.5f, 0f)));
                    i++;
                }
            }
            catch { }
        }

        private void TickDoorSounds()
        {
            float now = Mission.CurrentTime;
            if (_battle.Count == 0 || now < _battleCheck) return;
            _battleCheck = now + 0.1f;
            for (int b = 0; b < _battle.Count; b++)
            {
                var (id, ev, at) = _battle[b];
                bool playing = false;
                try { playing = ev != null && ev.IsPlaying(); } catch { }
                if (playing) continue;
                try { ev?.Release(); } catch { }
                try
                {
                    ev = SoundEvent.CreateEvent(id, Mission.Scene);
                    SotorSoundTest.BattleParams(ev, DoorBattleSize);
                    ev?.SetPosition(at);
                    ev?.Play();
                }
                catch { ev = null; }
                _battle[b] = (id, ev, at);
            }
        }

        private void StopDoorSounds()
        {
            foreach (var b in _battle) { try { b.ev?.Stop(); b.ev?.Release(); } catch { } }
            _battle.Clear();
        }
    }

    [HarmonyPatch(typeof(PrisonBreakCampaignBehavior), "GetPrisonGuardAgentData")]
    public static class SotorPrisonGuardSwap
    {

        private static readonly string[] GuardKinds =
        {
            "sotor_blood_dragon", "sotor_blood_dragon", "sotor_vampire_bloodsworn", "sotor_blood_dragon", "sotor_blood_dragon_knight",
            "sotor_blood_dragon", "sotor_blood_dragon_elite", "sotor_blood_dragon", "sotor_blood_knight", "sotor_blood_dragon_knight",
            "sotor_blood_dragon", "sotor_blood_dragon_elite",
        };
        private static int _next;

        internal static CharacterObject NextKind()
        {
            for (int tries = 0; tries < GuardKinds.Length; tries++)
            {
                CharacterObject kind = MBObjectManager.Instance.GetObject<CharacterObject>(GuardKinds[_next++ % GuardKinds.Length]);
                if (kind != null) return kind;
            }
            return null;
        }

        public static void Postfix(ref AgentData __result)
        {
            try
            {
                if (!SotorNativePrisonBreak.GuardsAreTheElders) return;
                for (int tries = 0; tries < GuardKinds.Length; tries++)
                {
                    CharacterObject kind = MBObjectManager.Instance.GetObject<CharacterObject>(GuardKinds[_next++ % GuardKinds.Length]);
                    if (kind == null) continue;
                    __result = new AgentData(new SimpleAgentOrigin(kind)).Equipment(kind.Equipment.Clone(false));
                    return;
                }
            }
            catch
            {

            }
        }
    }

    [HarmonyPatch(typeof(PrisonBreakCampaignBehavior), nameof(PrisonBreakCampaignBehavior.CreatePrisonBreakGuard))]
    public static class SotorPrisonGuardAge
    {
        public static void Postfix(LocationCharacter __result)
        {
            try
            {
                if (!SotorNativePrisonBreak.GuardsAreTheElders || __result?.AgentData?.AgentCharacter == null) return;
                int age = (int)__result.AgentData.AgentCharacter.GetBodyPropertiesMin().Age;
                if (age > 0) __result.AgentData.Age(age);
            }
            catch
            {

            }
        }
    }

    [HarmonyPatch(typeof(PrisonBreakMissionController), nameof(PrisonBreakMissionController.OnAgentInteraction))]
    public static class SotorPrisonerTalk
    {
        public static bool Prefix(PrisonBreakMissionController __instance, Agent userAgent, Agent agent)
        {
            try { return SotorPrisonBreakExtras.Current?.OnPrisonerE(__instance, userAgent, agent) ?? true; }
            catch { return true; }
        }
    }

    [ViewCreatorModule]
    public class SotorNativePrisonBreakViews
    {
        [ViewMethod(SotorNativePrisonBreak.FullMission)]
        public static MissionView[] OpenFull(Mission mission)
        {
            return new List<MissionView>
            {
                new MissionCampaignView(),
                new MissionConversationCameraView(),
                SandBoxViewCreator.CreateMissionConversationView(mission),
                ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                ViewCreator.CreateOptionsUIHandler(),
                ViewCreator.CreateMissionMainAgentEquipDropView(mission),
                new MissionSingleplayerViewHandler(),
                ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                ViewCreator.CreateMissionMainAgentEquipmentController(mission),
                new MusicSilencedMissionView(),
                ViewCreator.CreateMissionLeaveView(),
                SandBoxViewCreator.CreateMissionNameMarkerUIHandler(mission),

                new MissionItemContourControllerView(),
                new MissionAgentContourControllerView(),
                SandBoxViewCreator.CreateMissionAgentAlarmStateView(mission),
                ViewCreator.CreateSingleplayerMissionKillNotificationUIHandler(),
            }.ToArray();
        }
    }
}
