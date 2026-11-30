using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorCountessReturns : MissionLogic
    {
        internal const string MissionName = "SotorCountessReturns";
        internal static SotorCountessReturns Current;

        private static readonly Vec3 Gate = new Vec3(55.05f, 51.61f, 0.01f);
        private static readonly Vec2 Up = new Vec2(0f, 1f);
        private static readonly Vec3 HerSpot = new Vec3(25.58f, 67.01f, 21.45f);
        private static readonly Vec2 HerFacing = new Vec2(1f, 0f);
        private static readonly Vec3 GuardMuster = new Vec3(24.8f, 67.0f, 21.45f);
        private static readonly Vec2 HallSide = new Vec2(0f, 1f);
        private const float HerHealth = 2.5f, HalderHealth = 2f, Yields = 0.12f;

        private static readonly (Vec3 At, Vec2 Facing, (string Id, int Count)[] Men)[] WayUp =
        {

            (new Vec3(55.3f, 61.5f, 0.2f), new Vec2(0f, -1f), new[] { ("sotor_skeleton_swordsman", 5), ("sotor_skeleton_spearman", 5), ("sotor_skeleton_archer", 2) }),

            (new Vec3(55.4f, 68.0f, 0.2f), new Vec2(0f, -1f), new[] { ("sotor_skeleton_guard", 4), ("sotor_crypt_warrior", 3), ("sotor_crypt_guard", 3), ("sotor_skeleton_archer", 2) }),

            (new Vec3(54.5f, 76.0f, 0.3f), new Vec2(0f, -1f), new[] { ("sotor_crypt_guard", 3), ("sotor_crypt_warrior", 3), ("sotor_crypt_archer", 2) }),

            (new Vec3(39.5f, 78.0f, 12.5f), new Vec2(1f, 0f), new[] { ("sotor_grave_guard_spearman", 3), ("sotor_crypt_warrior", 3), ("sotor_grave_guard_archer", 2) }),
        };

        private static readonly (string Id, int Count)[] HallGuard =
        {
            ("sotor_grave_guardian", 3), ("sotor_grave_guard_seneschal", 2), ("sotor_grave_guard_spearman", 3), ("sotor_grave_marksman", 2),
        };

        internal enum Beat { None, GateTalk, Approach, Talking, Fighting, Down, Defeated, Executing, AfterTalk, Leaving, Lost }

        private static readonly Vec3 EndPlayer = new Vec3(28.6f, 67.0f, 21.50f);
        private static readonly Vec3 EndElder = new Vec3(26.9f, 65.5f, 21.56f);
        private static readonly Vec3 EndRowan = new Vec3(28.3f, 69.0f, 21.48f);
        private readonly SotorFade _fade = new SotorFade("The Countess returns");
        private SotorExecution _execution;
        private bool _endStaged;
        private bool _gateTalked;
        internal Beat Phase { get; private set; } = Beat.None;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        private Agent _player, _elder, _rowan, _countess, _halder, _down;
        private Team _ours, _wayUp, _hers;
        private readonly List<Agent> _posts = new List<Agent>();
        private readonly HashSet<Agent> _downed = new HashSet<Agent>();

        private SotorStoryFight _storyFight;
        private SotorStoryFight Story => _storyFight ?? (_storyFight = new SotorStoryFight(Mission, "The Countess returns"));
        private readonly List<Agent> _stepOut = new List<Agent>();
        private SotorElderFury _elderFury;
        private float _timer;
        private bool _yieldAsked, _staged, _fightAsked, _elderTalked, _charging;

        internal static Agent CountessAgent => Current?._countess;
        internal static Agent HalderAgent => Current?._halder;
        internal static Agent ElderAgent => Current?._elder;
        internal static void Fight() { if (Current != null) Current._fightAsked = true; }

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        private static bool _fromTheTown;

        public static Mission Open(bool fromTheTown = false)
        {
            _fromTheTown = fromTheTown;
            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Countess();
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(SotorBloodKeepMission.FightSceneId, "", false, DecalAtlasGroup.All);
            AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
            if (rec.PlayingInCampaignMode)
            {
                atmosphere.TimeInfo.TimeOfDay = 23f;
                rec.AtmosphereOnCampaign = atmosphere;
            }
            SotorLog.Info("The Countess returns: retaking the keep.");
            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new SotorNoTab(),
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new MissionConversationLogic(),
                new AgentHumanAILogic(),
                new SotorCountessReturns(),
            }.ToArray(), true, true);
        }

        public SotorCountessReturns()
        {
            Current = this;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { Mission.CanAgentRout_AdditionalCondition -= NoOneLeaves; } catch { }
            try { Story.End(); } catch { }
            if (Current == this) Current = null;
        }

        private bool NoOneLeaves(Agent a) => false;

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                SotorBloodKeepMission.Brighten(Mission, "the Countess's return");
                SotorVampireHouse.PaintBloodDragonBanners(Mission.Scene, "Countess's return");

                SotorBattleMusicView.Begin(150);

                Mission.SetMissionMode(MissionMode.Battle, true);
                Mission.IsFriendlyMission = false;
                Mission.IsInventoryAccessible = false;
                Mission.CanAgentRout_AdditionalCondition += NoOneLeaves;
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                _ours = Mission.Teams.Add(BattleSideEnum.Defender, c1, c2);
                Mission.PlayerTeam = _ours;

                Formation ours = _ours.GetFormation(FormationClass.Infantry);
                List<Vec3> spots = SpotsAround(Gate + new Vec3(0f, 1.5f, 0.2f), Up, 4);
                int s = 0;
                Vec3 Next() => s < spots.Count ? spots[s++] : Gate;
                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(_ours).InitialPosition(Gate + new Vec3(0f, 0f, 0.3f)).InitialDirection(Up)
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
                _player.FadeIn();
                _player.Formation = ours;
                _elder = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorDialogs.VampireId), Next(), Up, _ours, ours);
                if (_elder != null) _elderFury = SotorElderFury.Empower(_elder, "the Countess's return");
                Hero rowan = SotorBloodKeep.RowanJoined && SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan) == 0 ? SotorBloodKeep.RowanHero : null;
                if (rowan != null && rowan.IsAlive && rowan.CharacterObject != null) _rowan = Spawn(rowan.CharacterObject, Next(), Up, _ours, ours);

                _wayUp = Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2B1A3Au, 0xFF0A0A0Au);
                FormationClass[] classes = { FormationClass.Infantry, FormationClass.Ranged, FormationClass.Cavalry, FormationClass.HorseArcher };
                var placed = new List<string>();
                for (int p = 0; p < WayUp.Length; p++)
                {
                    var (at, facing, men) = WayUp[p];
                    List<CharacterObject> troops = Troops(men);
                    List<Vec3> where = SpotsAround(at, facing, troops.Count);
                    int n = Math.Min(troops.Count, where.Count);
                    Formation post = _wayUp.GetFormation(classes[p % classes.Length]);
                    post.BeginSpawn(n, false);
                    for (int i = 0; i < n; i++)
                    {
                        Agent g = Spawn(troops[i], where[i], facing, _wayUp, post);
                        if (g == null) continue;
                        try { g.SetWatchState(Agent.WatchState.Alarmed); } catch { }
                        _posts.Add(g);
                    }
                    post.EndSpawn();
                    post.SetMovementOrder(MovementOrder.MovementOrderStop);
                    post.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    placed.Add($"{n} of {troops.Count} at ({at.x:0}, {at.y:0}, {at.z:0})");
                }

                _hers = Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2B1A3Au, 0xFF0A0A0Au);
                AtPeace(true);
                Formation hall = _hers.GetFormation(FormationClass.Infantry);
                _countess = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), HerSpot, HerFacing, _hers, null);

                Hero halder = SotorBloodKeep.HalderTurned ? CampaignBehaviors.SotorMentorHeroes.Halder(false) : null;
                if (halder != null && halder.IsAlive && halder.CharacterObject != null)
                    _halder = Spawn(halder.CharacterObject, FirstSpot(HerSpot + Off(HerFacing, HallSide, -0.4f, 1.6f), HerFacing), HerFacing, _hers, null);
                List<CharacterObject> guard = Troops(HallGuard);
                List<Vec3> theirs = SpotsAround(GuardMuster, HerFacing, guard.Count * 2 + 8);

                theirs.RemoveAll(p =>
                {
                    Vec2 d = p.AsVec2 - HerSpot.AsVec2;
                    float ahead = d.x * HerFacing.x + d.y * HerFacing.y, across = Math.Abs(d.x * -HerFacing.y + d.y * HerFacing.x);
                    return d.LengthSquared < 0.8f || (_halder != null && p.AsVec2.DistanceSquared(_halder.Position.AsVec2) < 0.8f)
                           || (ahead > -0.6f && across < 1.5f);
                });
                int guards = 0;
                for (int i = 0; i < guard.Count && i < theirs.Count; i++)
                    if (Spawn(guard[i], theirs[i], HerFacing, _hers, hall) != null) guards++;
                foreach (Agent a in Mission.Agents) if (a != null && a != _player) NoTalk(a);

                foreach (Agent a in new[] { _player, _elder, _rowan }) if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }

                try { _ours?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop); } catch { }
                Phase = Beat.GateTalk;
                _gateTalked = false;
                if (_fromTheTown)
                {

                    _fromTheTown = false;
                    _gateTalked = true;
                    NoTalk(_elder);
                    Orders(true);
                    Phase = Beat.Approach;
                    _timer = 0f;
                    SotorLog.Info("The Countess returns: in from the town's road; no word at the gate.");
                }
                SotorLog.Info($"The Countess returns: the keep is hers: {_posts.Count} dead on the way up ({string.Join("; ", placed)}); "
                              + $"the Countess {(_countess != null ? "before the throne" : "MISSING")} with {guards} grave guard, Halder {(_halder != null ? "at her side" : "not here")}; "
                              + $"you with the Elder {(_elder != null ? "in" : "MISSING")} and Rowan {(_rowan != null ? "in" : "out")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"The Countess returns: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Agent Spawn(CharacterObject who, Vec3 at, Vec2 face, Team team, Formation formation)
        {
            if (who == null) return null;
            if (who.IsHero && who.HeroObject != null) SotorVampireHouse.FullHealth(who.HeroObject);
            var build = new AgentBuildData(new SimpleAgentOrigin(who)).Team(team).InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face).NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI);
            if (formation != null) build.Formation(formation);
            Agent a = Mission.SpawnAgent(build);
            if (a == null) return null;
            a.FadeIn();
            a.Health = a.HealthLimit;
            return a;
        }

        private static List<CharacterObject> Troops((string Id, int Count)[] men)
        {
            var list = new List<CharacterObject>();
            foreach (var (id, count) in men)
            {
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                if (troop == null) { SotorLog.Warn($"The Countess returns: no troop {id}."); continue; }
                for (int i = 0; i < count; i++) list.Add(troop);
            }
            return list;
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
                        if (!ground.IsValid || Math.Abs(ground.z - center.z) > 1.5f) continue;
                        PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                        Mission.Scene.GetNavMeshFaceIndex(ref r, ground, true);
                        if (!r.IsValid()) continue;
                        if (list.Any(q => q.DistanceSquared(ground) < spacing * spacing * 0.8f)) continue;
                        list.Add(ground);
                    }
            return list;
        }

        private Vec3 FirstSpot(Vec3 near, Vec2 facing)
        {
            List<Vec3> s = SpotsAround(near, facing, 1);
            return s.Count > 0 ? s[0] : near;
        }

        private static Vec3 Off(Vec2 fwd, Vec2 side, float along, float across) =>
            new Vec3(fwd.x * along + side.x * across, fwd.y * along + side.y * across, 0f);

        private static bool InHall(Vec3 p) => p.z > 20.5f && p.x < 37.6f && p.AsVec2.Distance(HerSpot.AsVec2) < 14f;

        private void AtPeace(bool peace)
        {
            if (_ours == null || _hers == null) return;
            _peace = peace;
            _ours.SetIsEnemyOf(_hers, !peace);
            _hers.SetIsEnemyOf(_ours, !peace);
        }

        private bool _peace;

        internal static bool HoldsCasting(Agent a)
        {
            var w = Current;
            return w != null && a != null && w._peace && w._hers != null && a.Team == w._hers && ReferenceEquals(w.Mission, Mission.Current);
        }

        private void Orders(bool force)
        {
            Formation ours = _ours?.GetFormation(FormationClass.Infantry);
            if (ours == null) return;
            bool posts = _posts.Any(g => g != null && g.IsActive());
            if (!force && posts == _charging) return;
            _charging = posts;
            try { ours.SetMovementOrder(posts ? MovementOrder.MovementOrderCharge : MovementOrder.MovementOrderFollow(_player)); }
            catch (Exception ex) { SotorLog.Warn($"The Countess returns: the order failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void NoTalk(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Add(a);
        }

        private void Talk(Agent with, string what)
        {
            try
            {
                if (with == null || !with.IsActive()) return;
                var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                if (talk != null) Uninteractable(talk).Remove(with);
                talk?.StartConversation(with, false);
                SotorLog.Info($"The Countess returns: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"The Countess returns: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                _fade.Tick(dt);
                _elderFury?.Tick(Mission);
                foreach (Agent a in _stepOut) StepOut(a);
                _stepOut.Clear();
                TickRecoveries();
                if (_yieldAsked) { _yieldAsked = false; Yield(); }
                switch (Phase)
                {
                    case Beat.GateTalk:
                        if (Talking) return;
                        if (!_gateTalked)
                        {
                            if (_timer < 1.2f) return;
                            _gateTalked = true;
                            if (_elder != null && _elder.IsActive()) { Talk(_elder, "the Elder's word at the gate"); return; }
                        }
                        NoTalk(_elder);
                        Orders(true);
                        Phase = Beat.Approach;
                        _timer = 0f;

                        SotorBattleMusicView.Begin(150);
                        return;
                    case Beat.Approach:

                        SotorBattleMusicView.Begin(150);
                        if (Talking || _player == null || !_player.IsActive()) return;
                        Orders(false);
                        if (_countess == null || !_countess.IsActive())
                        {
                            if (_timer > 2f) StartFight();
                            return;
                        }

                        if (!InHall(_player.Position)) return;
                        Phase = Beat.Talking;
                        _fightAsked = false;
                        AtYourBack();
                        SotorLog.Info($"The Countess returns: you step into the hall ({_posts.Count(g => g != null && g.IsActive())} of her dead still on the way up).");
                        Talk(_countess, "her words");
                        return;
                    case Beat.Talking:
                        if (Talking) return;
                        StartFight();
                        return;
                    case Beat.Fighting:
                        if (_countess == null || !_countess.IsActive()) { _countess = null; Defeated(); return; }

                        if (_countess.Health <= Math.Max(1.5f, _countess.HealthLimit * Yields) && !SotorCountessMist.Handled(_countess, _countess.HealthLimit * Yields)) Yield();
                        return;
                    case Beat.Down:
                        TickDown();
                        return;
                    case Beat.Defeated:

                        PlayWeary(_countess, false);
                        if (Talking) return;
                        if (_halder != null && _halder.IsActive()) HalderDies();
                        SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 2);
                        Phase = Beat.Executing;
                        _timer = 0f;
                        _execution = SotorExecution.Begin(_elder, _countess, () =>
                        {
                            _countess = null;
                            Phase = Beat.AfterTalk;
                            _timer = 0f;
                        }, "The Countess returns");
                        return;
                    case Beat.Executing:
                        PlayWeary(_countess, false);
                        _execution?.Tick(dt);
                        return;
                    case Beat.AfterTalk:
                        if (_timer < 1.5f || Talking) return;
                        if (!_elderTalked)
                        {
                            _elderTalked = true;
                            _timer = 0.6f;

                            if (_elder != null && _elder.IsActive() && _player != null)
                            {
                                Vec2 d = (_player.Position - _elder.Position).AsVec2;
                                if (d.LengthSquared > 0.01f) { d = d.Normalized(); _elder.LookDirection = new Vec3(d.x, d.y, 0f); _elder.SetMovementDirection(in d); }
                            }
                            Talk(_elder, "the Elder's word after her");
                            return;
                        }
                        Done();
                        return;
                    case Beat.Leaving:
                        if (_timer < 0.6f || Talking) return;
                        Phase = Beat.None;
                        Mission.EndMission();
                        return;
                    case Beat.Lost:
                        if (_timer < 3f) return;
                        Phase = Beat.None;
                        Mission.EndMission();
                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"The Countess returns: tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void AtYourBack()
        {
            MakeWholeAgain();
            if (_player == null) return;
            Vec2 back = -HerFacing;
            int k = 0;
            foreach (Agent a in new[] { _elder, _rowan })
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    Vec3 to = FirstSpot(_player.Position + Off(HerFacing, HallSide, -1.6f, k == 0 ? 1.2f : -1.2f), HerFacing);
                    if (a.Position.DistanceSquared(_player.Position) > 64f) a.TeleportToPosition(to);
                    Vec2 d = HerFacing;
                    a.LookDirection = new Vec3(d.x, d.y, 0f);
                }
                catch { }
                k++;
            }
            _ours.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
        }

        private void StartFight()
        {
            Phase = Beat.Fighting;
            _timer = 0f;

            Story.Begin();
            _downed.Clear();
            AtPeace(false);

            if (_countess != null && _countess.IsActive()) SotorBloodKeepMission.ArmCountess(_countess);
            SotorBattleMusicView.Begin(150);
            foreach (Agent a in new[] { _countess, _halder })
            {
                if (a == null || !a.IsActive()) continue;
                float hp = a.HealthLimit * (a == _countess ? HerHealth : HalderHealth);
                a.BaseHealthLimit = hp;
                a.HealthLimit = hp;
                a.Health = hp;
                a.SetMortalityState(Agent.MortalityState.Mortal);
                a.UpdateAgentProperties();
            }
            Formation hall = _hers.GetFormation(FormationClass.Infantry);
            foreach (Agent a in _hers.ActiveAgents.ToList())
            {
                try
                {
                    if (hall != null && a.Formation != hall) a.Formation = hall;
                    a.SetWatchState(Agent.WatchState.Alarmed);
                }
                catch { }
            }
            hall?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            hall?.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
            _ours.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            foreach (Agent a in new[] { _player, _elder, _rowan }) if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            SotorLog.Info($"The Countess returns: the fight in the hall is on (her health {_countess?.HealthLimit ?? 0:0}){(_fightAsked ? "" : " (her talk was cut short)")}.");
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (affectedAgent == null) return;

            SotorStoryFight.HoldAtOne(affectedAgent, _elder, _rowan, _countess);
            bool fighting = Phase == Beat.GateTalk || Phase == Beat.Approach || Phase == Beat.Talking || Phase == Beat.Fighting;

            if (affectedAgent == _elder || affectedAgent == _rowan)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                if (fighting && affectedAgent.Health <= 1.5f && !_downed.Contains(affectedAgent)) _stepOut.Add(affectedAgent);
                return;
            }
            if (Phase != Beat.Fighting) return;
            if (affectedAgent == _countess)
            {

                if (SotorCountessMist.Handled(affectedAgent, affectedAgent.HealthLimit * Yields)) return;
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                if (affectedAgent.Health <= Math.Max(1.5f, affectedAgent.HealthLimit * Yields)) _yieldAsked = true;
                return;
            }

        }

        private void HalderDies()
        {
            if (_halder == null) return;
            _halder = null;
            CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
            SotorLog.Info("The Countess returns: Halder falls.");
        }

        private void StepOut(Agent a)
        {
            if (a == null || !a.IsActive() || !_downed.Add(a)) return;
            Story.KnockDown(a);
        }

        private void TickRecoveries()
        {
            foreach (Agent a in Story.TickDowns(_ours?.GetFormation(FormationClass.Infantry))) _downed.Remove(a);
        }

        private void MakeWholeAgain()
        {
            Formation ours = _ours?.GetFormation(FormationClass.Infantry);
            Story.UpAll();
            foreach (Agent a in new[] { _elder, _rowan })
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    if (_downed.Contains(a)) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    a.Health = a.HealthLimit;
                    a.DisableScriptedMovement();
                    if (ours != null && a.Formation != ours) a.Formation = ours;
                }
                catch { }
            }
            _downed.Clear();
        }

        private void Yield()
        {
            if (Phase != Beat.Fighting || _countess == null || !_countess.IsActive()) return;
            Phase = Beat.Down;
            _timer = 0f;
            _staged = false;
            AtPeace(true);
            try { _wayUp?.SetIsEnemyOf(_ours, false); _ours?.SetIsEnemyOf(_wayUp, false); } catch { }
            Mission.SetMissionMode(MissionMode.StartUp, false);

            Story.KnockOut(_countess);

            if (_halder != null && _halder.IsActive()) Story.KnockOut(_halder);
            _down = _countess;
            int crumbled = 0;
            foreach (Team t in new[] { _hers, _wayUp })
                foreach (Agent a in t?.ActiveAgents.ToList() ?? new List<Agent>())
                    if (a != null && a != _countess && a != _halder) try { a.FadeOut(true, false); crumbled++; } catch { }
            _posts.Clear();
            MakeWholeAgain();
            foreach (Agent a in _ours.ActiveAgents) try { a.SetWatchState(Agent.WatchState.Patrolling); } catch { }
            _ours.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
            SotorBattleMusicView.End();
            SotorLog.Info($"The Countess returns: she is beaten down; {crumbled} of her dead crumble.");
        }

        private void TickDown()
        {
            if (!_staged)
            {
                if (_timer < 2.2f || _fade.Busy) return;
                _staged = true;
                _endStaged = false;
                _fade.Through(StageHerEnd, () => { _endStaged = true; _timer = 0f; });
                return;
            }
            if (!_endStaged) return;
            PlayWeary(_countess, false);
            if (_timer < 0.9f || Talking) return;
            Phase = Beat.Defeated;
            Talk(_countess, "her last words");
        }

        private void StageHerEnd()
        {
            if (_halder != null && _halder.IsActive()) { Agent h = _halder; Kill(h); HalderDies(); }
            Agent fallen = _down;
            _down = null;
            Story.WakeOut(fallen);
            try { fallen?.FadeOut(true, false); } catch { }

            Story.ClearHall(_player, _elder, _rowan);
            Vec2 face = (EndPlayer - HerSpot).AsVec2.Normalized();
            Vec3 her = SotorTalkStaging.Ground(Mission, HerSpot) ?? HerSpot;
            _countess = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), her, face, _hers, null);
            if (_countess != null)
            {
                _countess.SetMortalityState(Agent.MortalityState.Invulnerable);
                _countess.Health = Math.Max(1f, _countess.HealthLimit * 0.1f);
                try { _countess.SetAgentFlags(_countess.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                PlayWeary(_countess, true);
            }
            Place(_player, EndPlayer, her);
            Place(_elder, EndElder, her);
            Place(_rowan, EndRowan, her);
            MakeWholeAgain();
            foreach (Agent a in new[] { _elder, _rowan })
                if (a != null && a.IsActive()) try { a.Formation = null; a.SetWatchState(Agent.WatchState.Patrolling); } catch { }
            SotorLog.Info($"The Countess returns: her end is staged in the hall's middle (she {(_countess != null ? "stands holding her side" : "MISSING")}, "
                          + $"the Elder {(_elder != null && _elder.IsActive() ? "at her side" : "MISSING")}{(_rowan != null && _rowan.IsActive() ? ", Rowan by you" : "")}).");
        }

        private void Place(Agent a, Vec3 at, Vec3 look)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                Vec3 p = SotorTalkStaging.Ground(Mission, at) ?? FirstSpot(at, (look - at).AsVec2.Normalized());
                Vec2 d = (look - p).AsVec2;
                d = d.LengthSquared > 0.01f ? d.Normalized() : HerFacing;
                SotorTalkStaging.Put(a, p, d);
            }
            catch (Exception ex) { SotorLog.Warn($"The Countess returns: {a.Name} could not be placed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void Defeated()
        {
            SotorBattleMusicView.End();
            Story.ClearEffects();

            SotorBloodPath.Set(SotorCountessNight.KCountessEnd, 2);
            if (_halder != null && _halder.IsActive()) HalderDies();
            foreach (Team t in new[] { _hers, _wayUp })
                foreach (Agent a in t?.ActiveAgents.ToList() ?? new List<Agent>())
                    try { a.FadeOut(true, false); } catch { }
            Phase = Beat.AfterTalk;
            _timer = 0f;
            AtPeace(true);
            MakeWholeAgain();
            Mission.SetMissionMode(MissionMode.StartUp, false);
        }

        private void Done()
        {
            Phase = Beat.Leaving;
            _timer = 0f;
            SotorBloodPath.SetStep(SotorBloodPath.CountessReturned);
            SotorBloodPath.SetFlag(SotorKeepRoad.KRoadDone, false);

            SotorBloodPath.WaitUntilWitchingHour();
            SotorBloodPath.SetFlag(SotorBloodEnd.KWitchingNoticed, false);
            SotorBloodPathFlow.Notice("sotor_vp2_cr_done");
            SotorLog.Info("The Countess returns: she is dead and the keep is yours again; a day until the Elder's challenge.");
        }

        private void Lose()
        {
            if (Phase == Beat.Lost || Phase == Beat.Leaving) return;
            Phase = Beat.Lost;
            _timer = 0f;

            SotorBloodPathFlow.Slain("sotor_vp2_die_countess", () => SotorMentorHeroes.Countess(false), "the Countess's return was lost");
            SotorLog.Info("The Countess returns: you fall; the Path of Blood ends with you.");
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
            if (affectedAgent != null && affectedAgent == _halder) { HalderDies(); return; }
            if (affectedAgent == null || affectedAgent != _player) return;

            if (Phase != Beat.Leaving && Phase != Beat.Lost && Phase != Beat.None) Lose();
        }

        private void Kill(Agent a)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Mortal);
                var blow = new Blow(_player != null ? _player.Index : a.Index)
                {
                    DamageType = DamageTypes.Cut,
                    BaseMagnitude = 10000f,
                    GlobalPosition = a.Position,
                    DamagedPercentage = 1f,
                };
                a.Die(blow, Agent.KillInfo.Invalid);
            }
            catch
            {
                try { a.FadeOut(true, false); } catch { }
            }
        }

        private static void WalkTo(Agent agent, Vec3 to)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                agent.Formation = null;
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, to, false);
                agent.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
            }
            catch { }
        }

        private static void PlayAct(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try { agent.SetActionChannel(0, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); }
            catch { }
        }

        private static ActionIndexCache _wearyStart, _wearyLoop;
        private static bool _wearyMade;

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
            catch { }
        }
    }
}
