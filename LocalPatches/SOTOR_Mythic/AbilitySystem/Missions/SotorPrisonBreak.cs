using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions;
using SandBox.Missions.AgentBehaviors;
using SandBox.Missions.MissionLogics;
using SandBox.Objects;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorPrisonBreak : MissionLogic
    {
        internal const string MissionName = "SotorPrisonBreak";
        internal static SotorPrisonBreak Current;
        public const string KBrideFreed = "bp_bride_freed";

        internal const string QuestMap = "vlandia";

        private readonly PrisonMap _map;
        private Vec3 _exit, _prisoner;
        private const float SpouseNear = 14f;

        private static readonly string[] GuardKinds =
        {
            "sotor_vampire_spawn", "sotor_vampire_spawn", "sotor_vampire_bloodsworn", "sotor_vampire_bloodsworn", "sotor_vampire_bloodsworn",
            "sotor_blood_dragon", "sotor_blood_dragon", "sotor_blood_knight", "sotor_blood_knight", "sotor_blood_dragon_knight",
            "sotor_blood_dragon_knight", "sotor_blood_dragon_elite", "sotor_blood_dragon_elite", "sotor_blood_exemplar",
        };

        private const int RouteMen = 1, ReinforceAtStairs = 4, ReinforceUpstairs = 4;

        internal enum Beat { None, Briefing, Sneaking, Escaping, Freed, Lost, Left }
        internal Beat Phase { get; private set; } = Beat.None;

        internal static Beat CurrentBeat => Current?.Phase ?? (SotorPrisonBreakExtras.Briefing ? Beat.Briefing : Beat.None);

        private Agent _player, _spouse;
        private Team _ours, _guard;
        private readonly List<Agent> _guards = new List<Agent>();
        private SotorStealthRules _rules;
        private Hero _spouseHero;
        private float _timer;
        private bool _reinforced, _ending;
        private int _gi;

        internal static Agent SpouseAgent => Current?._spouse;

        private Agent _countess;
        private SotorBatsExit _batsExit;
        private bool _briefAsked;
        private const float BriefAfter = 1.2f, CountessBefore = 1.6f, BatsOut = 8f;

        internal static Agent CountessAgent => Current?._countess ?? SotorPrisonBreakExtras.Countess;
        internal static bool SpellsOn(Mission m) => Current != null && m != null && ReferenceEquals(Current.Mission, m);

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        internal static Hero Spouse => Hero.MainHero?.Spouse ?? SotorBloodPath.Bride();

        internal static bool Shielded(Hero h)
        {
            if (h == null || !SotorBloodPath.OnPath || SotorBloodPath.Flag(KBrideFreed)) return false;
            bool isBride = h == SotorBloodPath.Bride() || (SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone) && h == Hero.MainHero?.Spouse);
            if (!isBride) return false;
            bool hers = SotorBloodPath.AtLeast(SotorBloodPath.BrideTurned) || SotorBloodPath.Flag(SotorRoyalCourtship.KBrideAgreed);
            if (!hers || SotorBloodPath.AtLeast(SotorBloodPath.ElderFaced)) return false;
            return SotorBloodPath.Before(SotorBloodPath.WeddingDone) || SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismCountess;
        }

        internal static bool Needed =>
            SotorBloodEnd.CountessNightOpen && !SotorBloodPath.Flag(KBrideFreed) && Spouse != null && Spouse.IsAlive;

        public const string KHeldFromClan = "bp_spouse_held_from_clan";

        internal static void HoldTheSpouse()
        {
            Hero h = Spouse;
            Settlement seat = SotorTownMassacre.Seat();
            if (h == null || !h.IsAlive) return;
            try
            {
                if (h.PartyBelongedTo == MobileParty.MainParty && seat != null)
                    TeleportHeroAction.ApplyImmediateTeleportToSettlement(h, seat);
                Clan order = SotorElderKingdom.OrderClan;
                if (h.Clan == Clan.PlayerClan && order != null)
                {
                    h.Clan = order;
                    SotorBloodPath.SetFlag(KHeldFromClan);
                }
                SotorLog.Info($"Prison break: {h.Name} is held in {seat?.Name}'s prison by the Elder's knights (clan now {h.Clan?.Name}; in your party: {h.PartyBelongedTo == MobileParty.MainParty}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: {h.Name} could not be held in the city ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static bool UseOld;

        public static Mission Open(string map = null)
        {
            if (!UseOld)
            {
                SotorNativePrisonBreak.Start(map);
                return null;
            }
            return OpenOld(map);
        }

        private static Mission OpenOld(string map)
        {
            PrisonMap pm = PrisonMap.Find(map) ?? PrisonMap.Find(QuestMap) ?? PrisonMap.All[0];

            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(pm.Scene, pm.Levels, false, DecalAtlasGroup.All);

            rec.DisableCorpseFadeOut = true;
            SotorLog.Info($"Prison break: opening {pm.Scene} (the {pm.Id} map, level \"{pm.Levels}\""
                          + $"{(pm.Id != QuestMap ? $"; a test, the quest uses the {QuestMap} map" : "")}) for {Spouse?.Name}.");
            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new BattleAgentLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new MissionConversationLogic(),
                new AgentHumanAILogic(),
                new CorpseDraggingMissionLogic(),
                new SotorStealthRules("Prison break"),
                new SotorPrisonBreak(pm),
            }.ToArray(), true, true);
        }

        internal SotorPrisonBreak(PrisonMap map)
        {
            Current = this;
            _map = map ?? PrisonMap.Find(QuestMap) ?? PrisonMap.All[0];
            _start = _map.Start;
            _exit = _map.Exit;
            _prisoner = _map.Prisoner;
        }

        internal static string MapsLine()
        {
            PrisonMap q = PrisonMap.Find(QuestMap);
            return $"The quest uses the {QuestMap} map ({q?.Scene}; SotorPrisonBreak.QuestMap). Maps: "
                   + string.Join(", ", PrisonMap.All.Select(m => $"{m.Id} ({m.Scene})")) + ".";
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            StopDoorSounds();
            try { if (_spouse != null) SotorKnockDown.Up(_spouse); } catch { }

            if (Phase != Beat.None) CampaignBehaviors.SotorBloodEnd.DevastateSeat("the Elder's massacre, after the prison break");
            try { Mission.CanAgentRout_AdditionalCondition -= NoOneLeaves; } catch { }
            if (_rules != null) _rules.OnGeneralAlarm -= Roused;
            if (Phase == Beat.Freed) Freed();
            else if (Phase != Beat.None && !_slain)
            {
                SotorBloodPathFlow.Notice("sotor_vp2_pb_lost");
                SotorLog.Info("Prison break: not out with her; the Blood Dragons still hold her (try again from the city's menu).");
            }
            if (Current == this) Current = null;
        }

        private bool NoOneLeaves(Agent a) => false;

        private void Freed() => FreeTheSpouse(_spouseHero);

        internal static void FreeTheSpouse(Hero h)
        {
            SotorBloodPath.SetFlag(KBrideFreed);
            try
            {
                if (h != null && h.IsAlive && SotorBloodPath.Flag(KHeldFromClan) && h.Clan != Clan.PlayerClan)
                {
                    h.Clan = Clan.PlayerClan;
                    SotorBloodPath.SetFlag(KHeldFromClan, false);
                }
                if (h != null && h.IsAlive && h.PartyBelongedTo != MobileParty.MainParty)
                    AddHeroToPartyAction.Apply(h, MobileParty.MainParty, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: {h?.Name} could not join your party ({ex.GetType().Name}): {ex.Message}");
            }
            SotorBloodPathFlow.Notice("sotor_vp2_pb_done");
            SotorLog.Info($"Prison break: {h?.Name} is free and with you; the night over the rooftops is open.");
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                _spouseHero = Spouse;
                Mission.SetMissionMode(MissionMode.Stealth, true);
                Mission.IsInventoryAccessible = false;
                Mission.IsFriendlyMission = false;
                Mission.CanAgentRout_AdditionalCondition += NoOneLeaves;
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                _ours = Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                Mission.PlayerTeam = _ours;
                _guard = Mission.Teams.Add(BattleSideEnum.Defender, 0xFF5A0A0Au, 0xFF140404u);

                var posts = new List<(Vec3 at, Vec2 face)>();
                var routes = new List<(Vec3[] pts, bool sentry, Vec2 face)>();
                Vec3 start = _map.Start, prisoner = _map.Prisoner, stairs = _map.Stairs;
                GameEntity prisonerEntity = null;
                var passages = new List<Vec3>();
                var entities = new List<GameEntity>();
                Mission.Scene.GetEntities(ref entities);
                foreach (GameEntity e in entities)
                {

                    string en = null;
                    try { en = e.Name; } catch { }
                    if (en == "_barrier_passage_center") { passages.Add(e.GetGlobalFrame().origin); continue; }

                    if (e.HasTag("dynamic_patrol_area_tag"))
                    {
                        var pts = new List<(int idx, Vec3 at, Vec2 face, PatrolPoint pp)>();
                        for (int c = 0; c < e.ChildCount; c++)
                        {
                            GameEntity child = e.GetChild(c);
                            if (child == null) continue;
                            PatrolPoint pp = null;
                            for (int g2 = 0; g2 < child.ChildCount && pp == null; g2++) pp = child.GetChild(g2)?.GetFirstScriptOfType<PatrolPoint>();
                            if (pp == null) pp = child.GetFirstScriptOfType<PatrolPoint>();
                            MatrixFrame cf = child.GetGlobalFrame();
                            pts.Add((pp?.Index ?? c, cf.origin, cf.rotation.f.AsVec2, pp));
                        }
                        if (pts.Count == 0) continue;
                        pts.Sort((a, b) => a.idx.CompareTo(b.idx));
                        string group = pts.Select(p => p.pp?.SpawnGroupTag).FirstOrDefault(t => !string.IsNullOrEmpty(t));
                        if (group != "stealth_agent") continue;
                        bool sentry = pts.Count == 1 && pts[0].pp?.IsInfiniteWaitPoint == true;
                        routes.Add((pts.Select(p => p.at).ToArray(), sentry, pts[0].face));
                        continue;
                    }
                    string[] names = SotorTownMassacre.MarkerNames(e);
                    if (names.Length == 0) continue;
                    MatrixFrame g = e.GetGlobalFrame();
                    if (names.Contains("sp_guard")) posts.Add((g.origin, g.rotation.f.AsVec2));
                    else if (names.Contains("sp_player")) start = g.origin;
                    else if (names.Contains("sp_prison_break_prisoner")) { prisoner = g.origin; prisonerEntity = e; }
                    else if (names.Contains("sp_prison_break")) stairs = g.origin;
                }
                _stairs = stairs;
                _start = start;
                _prisoner = prisoner;

                _exit = _map.Exit;
                if (_map.ExitFromScene)
                {
                    Vec3 best = Vec3.Invalid;
                    foreach (Vec3 p in passages)
                        if (p.Distance(start) < ExitSearch && (!best.IsValid || p.Distance(start) < best.Distance(start))) best = p;
                    if (best.IsValid) _exit = best;
                }
                SotorLog.Info($"Prison break: the {_map.Id} map: start ({start.x:0.0}, {start.y:0.0}, {start.z:0.0}), her cell ({prisoner.x:0.0}, {prisoner.y:0.0}, {prisoner.z:0.0}), "
                              + $"the way out ({_exit.x:0.0}, {_exit.y:0.0}, {_exit.z:0.0}){(_map.ExitFromScene && _exit == _map.Exit ? " (no passage found by the start; the map's own)" : "")}.");
                SpawnGuards(posts, routes);

                foreach (var r in routes) _guardSpots.AddRange(r.pts);
                if (_map.ExtraPosts != null) foreach (var p in _map.ExtraPosts) _guardSpots.Add(p.At);
                if (_map.Upstairs.IsValid) _guardSpots.Add(_map.Upstairs);

                if (_spouseHero?.CharacterObject != null)
                {
                    SotorVampireHouse.FullHealth(_spouseHero);
                    _spouse = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(_spouseHero.CharacterObject))
                        .Team(_ours).InitialPosition(Ground(prisoner) + new Vec3(0f, 0f, 0.3f)).InitialDirection(Vec2.Forward)
                        .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
                    if (_spouse != null)
                    {
                        _spouse.FadeIn();
                        _spouse.SetMortalityState(Agent.MortalityState.Invulnerable);

                        SOTOR.AbilitySystem.SotorAgentSide.Remember(_spouse, _spouse.Team);
                        try { _spouse.SetTeam(null, false); } catch { }
                        try { _spouse.SetCrouchMode(true); } catch { }
                        try { _spouse.SetAgentFlags(_spouse.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }

                    }
                }

                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(_ours).InitialPosition(Ground(start) + new Vec3(0f, 0f, 0.3f)).InitialDirection(Toward(start, prisoner))
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
                _player.FadeIn();

                try { _player.UpdateSpawnEquipmentAndRefreshVisuals(Hero.MainHero.StealthEquipment); }
                catch (Exception ex) { SotorLog.Warn($"Prison break: your stealth gear was not put on ({ex.GetType().Name}): {ex.Message}"); }
                foreach (Agent a in Mission.Agents) if (a != null && a != _player && a != _spouse) NoTalk(a);

                _rules = Mission.GetMissionBehavior<SotorStealthRules>();
                if (_rules != null)
                {
                    foreach (Agent g in _guards) _rules.AddWatcher(g);
                    _rules.OnGeneralAlarm += Roused;

                    _rules.KeepWide = false;
                }
                _timer = 0f;
                _entrance = Ground(start);
                _inward = Toward(start, prisoner);
                StartDoorSounds();
                if (!SotorBloodPath.Flag(SotorBloodEnd.KBriefed) && SpawnCountess())
                {
                    Phase = Beat.Briefing;
                    if (_rules != null) _rules.Hushed = true;
                }
                else BeginSneaking();
                SotorLog.Info($"Prison break: {_guards.Count} of the Elder's knights in the prison; {_spouseHero?.Name} {(_spouse != null ? "in the deepest cell" : "MISSING")}; "
                              + $"you at the entrance{(Phase == Beat.Briefing ? ", the Countess with you" : "")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Prison break: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Vec3 _stairs, _entrance, _start;
        private const float EntranceClear = 8f, ExitSearch = 12f;
        private Vec2 _inward = Vec2.Forward;

        private bool SpawnCountess()
        {
            try
            {
                Hero c = CampaignBehaviors.SotorMentorHeroes.Countess();
                if (c?.CharacterObject == null) return false;
                Vec3 at = Ground(_entrance + new Vec3(_inward.x * CountessBefore, _inward.y * CountessBefore, 0f));
                if (!OnNavMesh(at)) at = Ground(_entrance + new Vec3(_inward.y * CountessBefore, -_inward.x * CountessBefore, 0f));
                _countess = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(c.CharacterObject))
                    .Team(_ours).InitialPosition(at + new Vec3(0f, 0f, 0.3f)).InitialDirection(-_inward)
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
                if (_countess == null) return false;
                _countess.FadeIn();
                _countess.SetMortalityState(Agent.MortalityState.Invulnerable);
                try { _countess.SetAgentFlags(_countess.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                try { _countess.SetMaximumSpeedLimit(0f, false); } catch { }
                try { _countess.SetLookAgent(_player); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: the Countess could not be placed at the entrance ({ex.GetType().Name}): {ex.Message}; straight in.");
                return false;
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

                Vec2 d = _exit.AsVec2 - _start.AsVec2;
                Vec2 outward = d.LengthSquared > 0.01f ? d.Normalized() : -_inward;
                Vec3 outside = _map.DoorSound ?? _exit + new Vec3(outward.x * DoorOut, outward.y * DoorOut, 1.5f);
                int i = 0;
                var found = new List<string>();
                foreach (string path in BattleLayers)
                {
                    int id = SoundEvent.GetEventIdFromString(path);
                    if (id < 0) continue;
                    Vec3 at = outside + new Vec3(-outward.y * (i - 1) * 1.5f, outward.x * (i - 1) * 1.5f, 0f);
                    _battle.Add((id, null, at));
                    found.Add(path.Substring(path.LastIndexOf('/') + 1));
                    i++;
                }
                SotorLog.Info($"Prison break: behind the door ({outside.x:0.0}, {outside.y:0.0}): the battle's layers [{string.Join(", ", found)}] of {BattleLayers.Length}.");
            }
            catch (Exception ex) { SotorLog.Warn($"Prison break: no battle behind the door ({ex.GetType().Name}): {ex.Message}"); }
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

        private void BeginSneaking()
        {
            Phase = Beat.Sneaking;
            _timer = 0f;
            if (_rules != null) _rules.Hushed = false;
        }

        private void TickBriefing()
        {
            if (_countess == null || !_countess.IsActive()) { BeginSneaking(); return; }
            if (!_briefAsked)
            {
                if (_timer < BriefAfter) return;
                _briefAsked = true;
                var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                if (talk != null) Uninteractable(talk).Remove(_countess);
                talk?.StartConversation(_countess, false);
                return;
            }
            if (Talking) return;
            if (!SotorBloodPath.Flag(SotorBloodEnd.KBriefed))
            {

                _briefAsked = false;
                _timer = 0f;
                return;
            }

            _batsExit = new SotorBatsExit(Mission, _countess, "Prison break");
            _batsExit.Burst();
            _batsExit.FlyTo(_entrance - new Vec3(_inward.x * BatsOut, _inward.y * BatsOut, 0f));
            _countess = null;
            BeginSneaking();
            SotorLog.Info("Prison break: her plan heard at the door; she leaves as bats and you go in.");
        }

        private void TakeTheSpot(Agent a, GameEntity spot)
        {
            try
            {
                if (spot == null) return;
                Vec3 at = spot.GlobalPosition;
                StandingPoint point = Mission.MissionObjects.OfType<StandingPoint>()
                    .Where(p => p != null && p.GameEntity != null && !p.HasUser && p.GameEntity.GlobalPosition.Distance(at) < 1.5f)
                    .OrderBy(p => p.GameEntity.GlobalPosition.DistanceSquared(at)).FirstOrDefault();
                if (point != null) a.UseGameObject(point, -1);
            }
            catch { }
        }

        private void SpawnGuards(List<(Vec3 at, Vec2 face)> posts, List<(Vec3[] pts, bool sentry, Vec2 face)> routes)
        {
            int men = 0, kept = 0, dropped = 0, sentries = 0, doubled = 0, extra = 0, extraWalks = 0, group = 0;
            _shifted = _skipped = 0;
            _spots.Clear();
            var standing = new List<(Vec3 at, Vec2 face, bool extraPost)>();
            var walking = new List<(Vec3[] route, bool extraWalk)>();
            foreach (var (raw, sentry, f) in routes)
            {
                Vec3[] route = raw.Select(Ground).Where(p => OnNavMesh(p) && p.Distance(_start) > EntranceClear).ToArray();
                if (route.Length == 0) { dropped++; continue; }
                kept++;

                if (sentry || route.Length == 1) standing.Add((route[0], f.LengthSquared > 0.01f ? f.Normalized() : Vec2.Forward, false));
                else walking.Add((route, false));
            }

            if (kept > 0)
            {
                foreach (var (at, f) in _map.ExtraPosts)
                {
                    Vec3 p = Ground(at);
                    if (!OnNavMesh(p)) { SotorLog.Warn($"Prison break: the extra post at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}) is off the navmesh; left empty."); continue; }
                    standing.Add((p, f.Normalized(), true));
                }
                foreach (Vec3[] raw in _map.ExtraPatrols)
                {
                    Vec3[] route = raw.Select(Ground).Where(OnNavMesh).ToArray();
                    if (route.Length == 0) { SotorLog.Warn($"Prison break: an extra patrol from ({raw[0].x:0.0}, {raw[0].y:0.0}, {raw[0].z:0.0}) is off the navmesh; left out."); continue; }
                    walking.Add((route, true));
                }
            }
            foreach (var (at, face, extraPost) in standing)
            {
                group++;
                Vec3 p = FreeSpot(at, group, extraPost ? "an extra post" : "a sentry");
                if (!p.IsValid) continue;
                if (SpawnGuard(p, face, new[] { p }, false, face) == null) continue;
                men++;
                Taken(p, group);
                if (extraPost) extra++; else sentries++;
            }
            foreach (var (route, extraWalk) in walking)
            {
                group++;
                int here = route.Length >= 4 && (_map.DoubleZ == null || _map.DoubleZ.Any(z => Math.Abs(route[0].z - z) < 1.5f)) ? 2 : RouteMen;
                if (here == 2) doubled++;
                if (extraWalk) extraWalks++;
                for (int m = 0; m < here; m++)
                {
                    int s = (m * route.Length / here) % route.Length;
                    int at = FreeStart(route, s, group);
                    if (at < 0) continue;
                    if (SpawnGuard(route[at], Toward(route[at], route[(at + 1) % route.Length]), route, false, null) == null) continue;
                    men++;
                    Taken(route[at], group);
                }
            }
            if (kept == 0)
            {
                foreach (var (at, f) in posts.Where(p => p.at.Distance(_start) > EntranceClear))
                {
                    group++;
                    Vec2 face = f.LengthSquared > 0.01f ? f.Normalized() : Vec2.Forward;
                    Vec3 p = FreeSpot(Ground(at), group, "an sp_guard post");
                    if (!p.IsValid) continue;
                    if (SpawnGuard(p, face, new[] { p }, false, face) == null) continue;
                    men++;
                    Taken(p, group);
                }
                SotorLog.Warn($"Prison break: no patrol areas in the scene; {men} guard(s) on its sp_guard posts instead (closest spacing {ClosestSpacing():0.0} m).");
                return;
            }
            SotorLog.Info($"Prison break: {men} guard(s) on the {_map.Id} map: {kept} of the scene's guard areas ({sentries} sentries standing, the rest walking, "
                          + $"{doubled} loop(s) with two men), {extra} extra post(s), {extraWalks} extra patrol(s); {dropped} area(s) dropped (too near the "
                          + $"entrance or off the navmesh); closest spacing {ClosestSpacing():0.0} m"
                          + (_shifted + _skipped > 0 ? $", {_shifted} moved and {_skipped} left out to keep them apart." : ", none moved."));
        }

        private const float MinGap = 5f, ClumpRange = 9.95f, SameFloor = 3f;
        private readonly List<(Vec3 at, int group)> _spots = new List<(Vec3, int)>();
        private int _shifted, _skipped;

        private static float Flat(Vec3 a, Vec3 b) => (a.AsVec2 - b.AsVec2).Length;

        private string Crowded(Vec3 p, int group)
        {
            var near = new List<Vec3>();
            foreach (var (q, g) in _spots)
            {
                if (Math.Abs(q.z - p.z) >= SameFloor) continue;
                float d = Flat(p, q);
                if (d < MinGap && g != group) return $"{d:0.0} m from another guard";
                if (d < ClumpRange) near.Add(q);
            }
            for (int i = 0; i < near.Count; i++)
                for (int j = i + 1; j < near.Count; j++)
                    if (Math.Abs(near[i].z - near[j].z) < SameFloor && Flat(near[i], near[j]) < ClumpRange)
                        return "a third man within 10 m of two others";
            return null;
        }

        private void Taken(Vec3 p, int group) => _spots.Add((p, group));

        private Vec3 FreeSpot(Vec3 p, int group, string what)
        {
            string why = Crowded(p, group);
            if (why == null) return p;
            foreach (float r in new[] { 2f, 3.5f, 5f })
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4.0;
                    Vec3 q = Ground(new Vec3(p.x + r * (float)Math.Cos(a), p.y + r * (float)Math.Sin(a), p.z));
                    if (Math.Abs(q.z - p.z) > 1f || !OnNavMesh(q) || q.Distance(_start) <= EntranceClear || Crowded(q, group) != null) continue;
                    _shifted++;
                    SotorLog.Info($"Prison break: {what} at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) moved {r:0.0} m ({why}).");
                    return q;
                }
            _skipped++;
            SotorLog.Info($"Prison break: {what} at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) left out ({why}; no free spot within 5 m).");
            return Vec3.Invalid;
        }

        private int FreeStart(Vec3[] route, int s, int group)
        {
            int n = route.Length;
            string first = null;
            for (int d = 0; d < n; d++)
                for (int sg = 1; sg >= -1; sg -= 2)
                {
                    if (d == 0 && sg < 0) continue;
                    int k = ((s + sg * d) % n + n) % n;
                    string why = Crowded(route[k], group);
                    if (why == null)
                    {
                        if (k != s)
                        {
                            _shifted++;
                            SotorLog.Info($"Prison break: a walker starts at his loop's point {k} instead of {s} ({first}).");
                        }
                        return k;
                    }
                    if (first == null) first = why;
                }
            _skipped++;
            SotorLog.Info($"Prison break: a walker on the loop from ({route[0].x:0.0}, {route[0].y:0.0}, {route[0].z:0.0}) left out ({first}).");
            return -1;
        }

        private float ClosestSpacing()
        {
            float best = float.MaxValue;
            for (int i = 0; i < _spots.Count; i++)
                for (int j = i + 1; j < _spots.Count; j++)
                    if (Math.Abs(_spots[i].at.z - _spots[j].at.z) < SameFloor)
                        best = Math.Min(best, Flat(_spots[i].at, _spots[j].at));
            return best == float.MaxValue ? 0f : best;
        }

        private static MBActionSet? _banditSet;

        private CharacterObject NextGuard()
        {
            for (int k = 0; k < GuardKinds.Length; k++)
            {
                CharacterObject c = MBObjectManager.Instance.GetObject<CharacterObject>(GuardKinds[MBRandom.RandomInt(GuardKinds.Length)]);
                if (c != null) return c;
            }
            return null;
        }

        private Agent SpawnGuard(Vec3 at, Vec2 face, Vec3[] route, bool pingPong, Vec2? sentryFacing,
                                 CharacterObject troop = null, bool alarmable = true, bool listed = true)
        {
            troop = troop ?? NextGuard();
            if (troop == null) return null;
            Agent a = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(troop))
                .Team(_guard).InitialPosition(at + new Vec3(0f, 0f, 0.3f)).InitialDirection(face)
                .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
            if (a == null) return null;
            a.FadeIn();
            try
            {
                AgentNavigator nav = a.GetComponent<CampaignAgentComponent>().CreateAgentNavigator();
                nav.AddBehaviorGroup<DailyBehaviorGroup>();
                nav.AddBehaviorGroup<InterruptingBehaviorGroup>();
                nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
                AlarmedBehaviorGroup alarmed = nav.GetBehaviorGroup<AlarmedBehaviorGroup>();
                alarmed.AddBehavior<CautiousBehavior>();
                alarmed.AddBehavior<FightBehavior>();
                nav.GetBehaviorGroup<DailyBehaviorGroup>().AddBehavior<SotorRouteBehavior>().SetRoute(route, pingPong, sentryFacing);
                if (_banditSet == null) _banditSet = MBGlobals.GetActionSet("as_human_hideout_bandit");
                AnimationSystemData anim = a.Monster.FillAnimationSystemData(_banditSet.Value, troop.GetStepSize(), false);
                a.SetActionSet(ref anim);
                if (alarmable) a.SetAgentFlags(a.GetAgentFlags() | CanGetAlarmed);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: a guard's watch failed ({ex.GetType().Name}): {ex.Message}");
            }
            if (listed) _guards.Add(a);
            _gi++;
            return a;
        }

        private const AgentFlag CanGetAlarmed = (AgentFlag)0x10000;

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        internal static void Escape()
        {
            if (Current == null || Current.Phase != Beat.Sneaking) return;
            Current._escapeAsked = true;
        }

        private bool _escapeAsked;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                _batsExit?.Tick(dt);
                TickDoorSounds();
                if (_rouseAsked)
                {
                    _rouseAsked = false;
                    Reinforce("the prison is roused");
                }
                if (_doorAsked)
                {
                    _doorAsked = false;
                    SpawnDoorSquad();
                }
                if (_door.Count > 0) TickDoorSquad();
                switch (Phase)
                {
                    case Beat.Briefing:
                        TickBriefing();
                        return;
                    case Beat.Sneaking:
                        if (_escapeAsked && !Talking) StartEscape();
                        return;
                    case Beat.Escaping:
                        if (_spouseDown) TickHerRise();
                        else if (_spouseFalls) KnockHerDown();
                        if (_player == null || !_player.IsActive()) return;
                        KeepHerClose();
                        TickWaves();

                        TickExitDoor();
                        return;
                    case Beat.Freed:
                    case Beat.Lost:
                        if (_ending || _timer < (Phase == Beat.Lost ? 3f : 0.6f)) return;
                        _ending = true;
                        if (Phase == Beat.Lost) Phase = Beat.Left;
                        Mission.EndMission();
                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: a tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StartEscape()
        {
            _escapeAsked = false;
            Phase = Beat.Escaping;
            _timer = 0f;
            NoTalk(_spouse);
            try { Mission.SetMissionMode(MissionMode.Battle, false); } catch { }
            if (_spouse != null && _spouse.IsActive())
            {
                try { if (_spouse.CurrentlyUsedGameObject != null) _spouse.StopUsingGameObject(false); } catch { }

                try { _spouse.SetTeam(_ours, true); } catch { }
                try { _spouse.SetCrouchMode(false); } catch { }
                try { _spouse.SetAgentFlags(_spouse.GetAgentFlags() | AgentFlag.CanAttack); } catch { }

                try { _spouse.SetMortalityState(Agent.MortalityState.Mortal); } catch { }
                Formation f = _ours.GetFormation(FormationClass.Infantry);
                _spouse.Formation = f;
                try { f?.SetMovementOrder(MovementOrder.MovementOrderFollow(_player)); } catch { }
            }
            Reinforce("she is freed");
            foreach (Agent g in _guards) if (g != null && g.IsActive()) try { _rules?.Aggro(g, true); g.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            _doorAsked = true;
            _waveTotal = PathLength(_prisoner, _exit, out _wavePathOk);
            PlaceExitDoor();
            SotorLog.Info("Prison break: she is out of the cell and with you; the whole prison is roused.");
        }

        private const int DoorSquadMen = 3;
        private const float DoorSquadIn = 4f, DoorSquadSpacing = 1.75f, DoorEngage = 15f, DoorSee = 20f, BarkTime = 2.8f;

        private const string ExemplarTroop = "sotor_blood_dragon_elite";

        private const float DoorTalkReach = 15f;
        private bool _doorTalking, _doorTalked, _doorTalkEnded;
        private float _doorTalkSince;

        internal static Agent DoorLeader => Current?._exemplar ?? SotorPrisonBreakExtras.Exemplar;

        internal static bool RowanSendsWord
        {
            get
            {
                try { return CampaignBehaviors.SotorBloodKeep.RowanJoined && CampaignBehaviors.SotorBloodKeep.RowanHero?.IsAlive == true; }
                catch { return false; }
            }
        }
        internal static bool DoorTalkOpen => (Current != null && Current._doorTalking && !Current._doorTalked) || SotorPrisonBreakExtras.DoorTalkOpen;

        internal static void DoorTalkDone()
        {
            var p = Current;
            if (p == null) { SotorPrisonBreakExtras.DoorTalkDone(); return; }
            p._doorTalked = true;
            p._saidSee = p._saidOrder = true;
            p._doorTalkEnded = true;
        }

        private void StartDoorTalk()
        {
            _doorTalking = true;
            try { _guard?.SetIsEnemyOf(_ours, false); } catch { }
            try
            {
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(_exemplar, false);
                SotorLog.Info("Prison break: the Blood Dragon at the door speaks to you.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: the door's talk did not start ({ex.GetType().Name}): {ex.Message}");
                _doorTalking = false;
                try { _guard?.SetIsEnemyOf(_ours, true); } catch { }
            }
        }
        private readonly List<Agent> _door = new List<Agent>();
        private Agent _exemplar;
        private CharacterObject _exemplarKind;
        private bool _doorAsked, _doorHit, _doorEngaged, _saidSee, _saidOrder, _orderPending;
        private float _doorCheck, _barkOrderAt, _seeAt = -100f;

        private void SpawnDoorSquad()
        {
            try
            {
                Vec2 d = _start.AsVec2 - _exit.AsVec2;
                Vec2 inward = d.LengthSquared > 0.25f ? d.Normalized() : _inward;
                Vec3 center = Ground(new Vec3(_exit.x + inward.x * DoorSquadIn, _exit.y + inward.y * DoorSquadIn, _start.z));
                List<Vec3> spots = SpotsAround(center, inward, DoorSquadMen + 1, DoorSquadSpacing);
                CharacterObject kind = MBObjectManager.Instance.GetObject<CharacterObject>(ExemplarTroop);
                for (int i = 0; i < spots.Count; i++)
                {
                    Vec3 p = spots[i];
                    bool leader = i == 0 && kind != null;
                    Agent a = SpawnGuard(p, inward, new[] { p }, false, inward, leader ? kind : null, false, false);
                    if (a == null) continue;
                    NoTalk(a);
                    _door.Add(a);
                    if (leader) { _exemplar = a; _exemplarKind = kind; }
                }
                SotorLog.Info($"Prison break: the Blood Dragon{(_exemplar == null ? " (MISSING: no " + ExemplarTroop + ")" : "")} and "
                              + $"{_door.Count - (_exemplar != null ? 1 : 0)} knights hold the door at ({center.x:0.0}, {center.y:0.0}, {center.z:0.0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: the door's squad could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickDoorSquad()
        {
            float now = Mission.CurrentTime;
            if (_orderPending && now >= _barkOrderAt)
            {
                _orderPending = false;
                if (_exemplar != null && _exemplar.IsActive()) SayDoor("order");
            }

            if (_doorTalking && (_doorTalkEnded || (!Talking && now > _doorTalkSince + 1f)))
            {
                if (!Talking)
                {
                    _doorTalking = false;
                    _doorTalked = true;
                    try { _guard?.SetIsEnemyOf(_ours, true); } catch { }
                    EngageDoor("the talk is over");
                }
                return;
            }
            if (_doorTalking) return;
            if (_doorHit) { _doorHit = false; EngageDoor("one of them was struck"); }
            if (now < _doorCheck || _player == null || !_player.IsActive()) return;
            _doorCheck = now + 0.25f;
            if (_doorEngaged) return;

            if (!_doorTalked && DoorStruck()) { _doorTalked = true; EngageDoor("you struck first"); return; }

            if (!_doorTalked && _exemplar != null && _exemplar.IsActive())
            {

                if (_player.Position.Distance(_exemplar.Position) <= DoorTalkReach && !Talking
                    && Sees(_exemplar.Position + new Vec3(0f, 0f, 1.6f), _player.Position + new Vec3(0f, 0f, 1.6f)))
                {
                    _doorTalkSince = now;
                    StartDoorTalk();
                }
                return;
            }
            foreach (Agent a in _door)
            {
                if (a == null || !a.IsActive()) continue;
                bool you = a.Position.Distance(_player.Position) <= DoorEngage;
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
            foreach (Agent a in _door)
            {
                if (a == null || !a.IsActive()) continue;
                try { a.SetAgentFlags(a.GetAgentFlags() | CanGetAlarmed); } catch { }
                _rules?.AddWatcher(a);
                try { _rules?.Aggro(a, true); a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
                if (!_guards.Contains(a)) _guards.Add(a);
            }
            SotorLog.Info($"Prison break: the door's squad engages ({why}).");

        }

        private readonly Dictionary<Agent, float> _doorHp = new Dictionary<Agent, float>();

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

        private void SayDoor(string kind)
        {
            if (kind == "see") { if (_saidSee) return; _saidSee = true; _seeAt = Mission.CurrentTime; }
            else if (kind == "order") { if (_saidOrder) return; _saidOrder = true; }
            BarkLine(_exemplarKind, "sotor_vp2_pb_exemplar_" + kind);
        }

        private static void BarkLine(BasicCharacterObject who, string id)
        {
            if (who == null) return;
            try
            {
                TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, 2800, who);
                CampaignBehaviors.SotorVoiceActingCompat.Speak(null, who as CharacterObject, line.ToString());
                SotorLog.Info($"Prison break: the Blood Dragon says \"{line}\" ({id}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: the Blood Dragon's line {id} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _rouseAsked;

        private void Roused()
        {
            if (Phase != Beat.Sneaking) return;
            _rouseAsked = true;
        }

        private const float WaveTwoAt = 0.5f, DoorSideIn = 10f;
        private bool _waveTwoDone, _wavePathOk;
        private float _waveTotal = -1f, _waveCheck;

        private void Reinforce(string why)
        {
            if (_reinforced) return;
            _reinforced = true;
            Vec3 at = WaveOneSpot(out string from);
            if (!at.IsValid)
            {
                at = _stairs.IsValid && _stairs != Vec3.Zero ? _stairs : _map.Stairs;
                from = "the stairs";
            }
            int made = SpawnWave(at, Toward(at, _prisoner), ReinforceAtStairs);
            try { SoundEvent.PlaySound2D("event:/alerts/horns/attack"); } catch { }
            MBInformationManager.AddQuickInformation(SotorText.GetObject("sotor_vp2_pb_alarm"));
            SotorLog.Info($"Prison break: wave one: {made} more of the Elder's knights pour in from {from} ({why}).");
        }

        private const float WaveOneAt = 22f, WaveOneMin = 12f, WaveOneMax = 40f;
        private readonly List<Vec3> _guardSpots = new List<Vec3>();

        private Vec3 WaveOneSpot(out string how)
        {
            how = "";
            try
            {
                float cellOut = PathLength(_prisoner, _exit, out bool okOut);
                Vec3 eye = _player != null && _player.IsActive() ? _player.Position + new Vec3(0f, 0f, 1.6f) : _prisoner + new Vec3(0f, 0f, 1.6f);
                Vec3 best = Vec3.Invalid;
                float bestScore = float.MaxValue, bestD = 0f;
                bool bestHidden = false;
                foreach (Vec3 p in _guardSpots)
                {
                    if (!p.IsValid || p.Distance(_prisoner) > WaveOneMax) continue;
                    float d = PathLength(_prisoner, p, out bool ok);
                    if (!ok || d < WaveOneMin || d > WaveOneMax) continue;
                    if (okOut && PathLength(p, _exit, out _) >= cellOut - 3f) continue;
                    bool hidden = !Sees(eye, p + new Vec3(0f, 0f, 1.2f));
                    float score = Math.Abs(d - WaveOneAt) + (hidden ? 0f : 15f);
                    if (score < bestScore) { bestScore = score; best = p; bestD = d; bestHidden = hidden; }
                }
                if (best.IsValid) how = $"a guard's spot {bestD:0} m from her cell{(bestHidden ? ", out of sight" : "")}";
                return best;
            }
            catch { return Vec3.Invalid; }
        }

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

        private void TickWaves()
        {
            if (_waveTwoDone || _waveTotal <= 0f || Mission.CurrentTime < _waveCheck) return;
            _waveCheck = Mission.CurrentTime + 0.5f;
            float left = _wavePathOk ? PathLength(_player.Position, _exit, out bool ok) : _player.Position.Distance(_exit);
            if (left > _waveTotal * WaveTwoAt) return;
            _waveTwoDone = true;
            Vec3 at = Ground(_map.Upstairs);
            float atLeft = _wavePathOk ? PathLength(at, _exit, out _) : at.Distance(_exit);
            string from = "the map's second spot";
            if (!at.IsValid || atLeft >= left - 3f)
            {
                Vec2 d = _start.AsVec2 - _exit.AsVec2;
                Vec2 inward = d.LengthSquared > 0.25f ? d.Normalized() : _inward;
                at = Ground(new Vec3(_exit.x + inward.x * DoorSideIn, _exit.y + inward.y * DoorSideIn, _start.z));
                from = "just inside the door";
            }
            int made = SpawnWave(at, Toward(at, _player.Position), ReinforceUpstairs);
            try { SoundEvent.PlaySound2D("event:/alerts/horns/attack"); } catch { }
            SotorLog.Info($"Prison break: wave two: {made} of the Elder's knights come at you from {from} ({left:0} of {_waveTotal:0} m left).");
        }

        private int SpawnWave(Vec3 at, Vec2 face, int men)
        {
            int made = 0;
            foreach (Vec3 p in SpotsAround(at, face, men))
            {
                Agent a = SpawnGuard(p, face, new[] { p }, false, null);
                if (a == null) continue;
                _rules?.AddWatcher(a);
                try { _rules?.Aggro(a, true); a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
                NoTalk(a);
                made++;
            }
            return made;
        }

        private float PathLength(Vec3 a, Vec3 b, out bool ok)
        {
            ok = false;
            try
            {
                var wa = new WorldPosition(Mission.Scene, UIntPtr.Zero, a, false);
                var wb = new WorldPosition(Mission.Scene, UIntPtr.Zero, b, false);
                if (Mission.Scene.GetPathDistanceBetweenPositions(ref wa, ref wb, 0.3f, out float len) && len > 0.1f) { ok = true; return len; }
            }
            catch { }
            return a.Distance(b);
        }

        private const float DoorWidth = 2.4f, DoorHeight = 3f, DoorStandIn = 1.2f;
        private SotorArenaExitDoor _exitDoor;

        private void PlaceExitDoor()
        {
            if (_exitDoor != null) return;
            try
            {
                Vec2 d = _start.AsVec2 - _exit.AsVec2;
                Vec2 inward = d.LengthSquared > 0.25f ? d.Normalized() : _inward;
                Vec3 standAt = new Vec3(_exit.x + inward.x * DoorStandIn, _exit.y + inward.y * DoorStandIn, _exit.z);
                _exitDoor = SotorArenaExitDoor.PlaceFacing(Mission.Scene, "the prison's door", standAt, new Vec2(-inward.x, -inward.y),
                    DoorWidth, DoorHeight, "sotor_vp2_pb_door_leave", out string how);
                if (_exitDoor == null) { SotorLog.Warn("Prison break: the way out's door could not be made; Tab still leaves."); return; }
                _exitDoor.Open = false;
                _exitDoor.OnLeave = () =>
                {
                    if (Phase != Beat.Escaping) return;
                    Out();
                };
                SotorLog.Info($"Prison break: the way out is a door ({how}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Prison break: the way out's door failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickExitDoor()
        {
            if (_exitDoor == null) return;
            bool withYou = _spouse == null || !_spouse.IsActive() || (!_spouseDown && _spouse.Position.Distance(_player.Position) <= SpouseNear);
            if (_exitDoor.Open != withYou) _exitDoor.Open = withYou;
        }

        private float _orderAt;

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
                try
                {
                    var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, _spouse.Position, false);
                    _spouse.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack);
                }
                catch { }
                SotorKnockDown.Fall(_spouse);
            }
            catch { }
            SotorLog.Info($"Prison break: {_spouseHero?.Name} is knocked down (back on her feet in {RiseAfter:0} s).");
        }

        private void TickHerRise()
        {
            if (_spouse == null || !_spouse.IsActive()) { _spouseDown = false; return; }
            float t = Mission.CurrentTime - _spouseDownAt;
            if (t < RiseAfter) { SotorKnockDown.Tick(_spouse, t, RiseAfter); return; }
            _spouseDown = false;
            SotorKnockDown.Up(_spouse);
            try { _spouse.DisableScriptedMovement(); } catch { }
            try { _spouse.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
            try
            {
                _spouse.Health = Math.Max(_spouse.Health, _spouse.HealthLimit * RiseHealth);
                _spouse.SetMortalityState(Agent.MortalityState.Mortal);
                _spouse.SetAgentFlags(_spouse.GetAgentFlags() | AgentFlag.CanAttack);
            }
            catch { }
            _orderAt = 0f;
            SotorLog.Info($"Prison break: {_spouseHero?.Name} rises again ({_spouse.Health:0} hp).");
        }

        private void KeepHerClose()
        {
            if (_spouse == null || !_spouse.IsActive() || _spouseDown || Mission.CurrentTime < _orderAt) return;
            _orderAt = Mission.CurrentTime + 2f;
            try { _spouse.Formation?.SetMovementOrder(MovementOrder.MovementOrderFollow(_player)); } catch { }
        }

        private void Out()
        {
            if (Phase != Beat.Escaping) return;
            SotorLog.Info($"Prison break: out of the prison with {_spouseHero?.Name} ({_timer:0} s after the cell).");
            Phase = Beat.Freed;
            _timer = 0f;
        }

        public override void OnObjectUsed(Agent userAgent, UsableMissionObject usedObject)
        {
            base.OnObjectUsed(userAgent, usedObject);
            if (Phase == Beat.Escaping && userAgent != null && userAgent == _player && usedObject is SandBox.Objects.PassageUsePoint
                && userAgent.Position.Distance(_exit) < 6f && (_spouse == null || _spouse.Position.Distance(_player.Position) <= SpouseNear))
                Out();
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);

            if (affectedAgent != null && !_doorEngaged && _door.Contains(affectedAgent) && (affectorAgent == null || affectorAgent.Team != _guard))
                _doorHit = true;
            if (affectedAgent == null || affectedAgent != _spouse) return;
            if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
            if (Phase == Beat.Escaping && affectedAgent.Health <= 1.5f && !_spouseDown) _spouseFalls = true;
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);

            if (affectedAgent != null && affectedAgent == _exemplar)
            {
                _exemplar = null;
                _orderPending = false;
                if (!_ending && (agentState == AgentState.Killed || agentState == AgentState.Unconscious)) SayDoor("falls");
                return;
            }
            if (affectedAgent == null || affectedAgent != _player) return;
            if (Phase != Beat.Sneaking && Phase != Beat.Escaping) return;
            Phase = Beat.Lost;
            _timer = 0f;

            _slain = true;
            SotorBloodPathFlow.Slain("sotor_vp2_die_prison", () => CampaignBehaviors.SotorMentorHeroes.Elder(false), "the prison break was lost");
            SotorLog.Info("Prison break: you fall; the Path of Blood ends with you.");
        }

        private bool _slain;

        private void NoTalk(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Add(a);
        }

        private Vec3 Ground(Vec3 p)
        {
            Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 0.6f), false).GetGroundVec3();
            return g.IsValid && Math.Abs(g.z - p.z) < 2f ? g : p;
        }

        private bool OnNavMesh(Vec3 p)
        {
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            return r.IsValid();
        }

        private static Vec2 Toward(Vec3 from, Vec3 to)
        {
            Vec2 d = to.AsVec2 - from.AsVec2;
            return d.LengthSquared > 0.01f ? d.Normalized() : Vec2.Forward;
        }

        private List<Vec3> SpotsAround(Vec3 center, Vec2 facing, int count, float spacing = 1.2f)
        {
            var list = new List<Vec3>();
            Vec2 side = new Vec2(-facing.y, facing.x);
            for (int ring = 0; ring <= 8 && list.Count < count; ring++)
                for (int j = -ring; j <= ring && list.Count < count; j++)
                    for (int i = -ring; i <= ring && list.Count < count; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                        Vec2 d = side * (i * spacing) - facing * (j * spacing);
                        Vec3 probe = new Vec3(center.x + d.x, center.y + d.y, center.z + 0.6f);
                        Vec3 ground = new WorldPosition(Mission.Scene, UIntPtr.Zero, probe, false).GetGroundVec3();
                        if (!ground.IsValid || Math.Abs(ground.z - center.z) > 1.5f || !OnNavMesh(ground)) continue;
                        if (list.Any(q => q.DistanceSquared(ground) < spacing * spacing * 0.8f)) continue;
                        list.Add(ground);
                    }
            return list;
        }
    }

    internal sealed class PrisonMap
    {
        internal string Id, Scene, Levels;
        internal Vec3 Start, Prisoner, Stairs, Exit, Upstairs;
        internal bool ExitFromScene;
        internal float ExitReach = 3f;
        internal Vec3? DoorSound;
        internal float[] DoubleZ;
        internal (Vec3 At, Vec2 Facing)[] ExtraPosts = new (Vec3, Vec2)[0];
        internal Vec3[][] ExtraPatrols = new Vec3[0][];

        private const float S2 = 0.7071f;

        internal static readonly PrisonMap[] All =
        {

            new PrisonMap
            {
                Id = "vlandia", Scene = "sotor_prison_dungeon", Levels = "prison_break",
                Start = new Vec3(204.54f, 207.66f, -0.02f),
                Prisoner = new Vec3(143.41f, 146.83f, -19.62f),
                Stairs = new Vec3(210.40f, 194.59f, 0.0f),
                Exit = new Vec3(204.50f, 209.40f, 0.0f),
                Upstairs = new Vec3(153.9f, 194.8f, -9.6f),
                DoubleZ = new[] { -9.6f, -19.6f },
                ExtraPosts = new[]
                {
                    (new Vec3(154.2f, 197.2f, -9.4f), new Vec2(0f, 1f)),
                    (new Vec3(140.2f, 195.2f, -13.8f), new Vec2(-S2, -S2)),
                    (new Vec3(107.2f, 185.2f, -17.9f), new Vec2(S2, -S2)),
                    (new Vec3(115.2f, 158.2f, -19.5f), new Vec2(S2, -S2)),
                },
            },

        };

        internal static PrisonMap Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            id = id.Trim().ToLowerInvariant();
            PrisonMap exact = All.FirstOrDefault(m => m.Id == id);
            if (exact != null) return exact;
            var starts = All.Where(m => m.Id.StartsWith(id, StringComparison.Ordinal)).ToList();
            return starts.Count == 1 ? starts[0] : null;
        }
    }
}
