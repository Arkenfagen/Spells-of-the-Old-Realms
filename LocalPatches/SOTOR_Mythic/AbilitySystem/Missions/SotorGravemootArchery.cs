using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootArchery : SotorGravemootRound
    {
        protected override string Name => "archery";
        protected override string KeepArenaSetTag => "tournament_archery";

        private const int TargetCount = 28, BloodbathAt = 14, CountAt = 13, EntrantCount = 8;
        private const float RoundLimit = 300f, FocusDelay = 9f;
        private const string BowId = "hunting_bow", ArrowsId = "default_arrows";
        private const string HornEvent = "event:/alerts/horns/attack";
        private static readonly (string Id, int Weight)[] Servants = { ("sotor_vashti_slave", 1), ("sotor_vashti_slave_woman", 1) };
        private const string ArcherySetTag = "tournament_archery";

        internal const int PenFaces = 7600;
        private const float LineX = 400.2f, ArcherSpacing = 1.5f;
        private const float BarrierX = 402.0f, BarrierY0 = 417.6f, BarrierY1 = 454.9f;
        private const float EastWallX = 433.0f, SouthWallY = 420.0f, NorthWallY = 453.0f;
        private const float TargetMinX = 405f, TargetMaxX = 431f, TargetMinY = 421.9f, TargetMaxY = 451.1f;
        private static readonly Vec2 Facing = new Vec2(1f, 0f);
        private const float LineCenterY = 436.5f;

        private const string WallPrefab = "_barrier_04x04m", AiWallPrefab = "_barrier_ai_08x04m";
        private const float WallThickness = 0.3f, WallBelow = 0.6f, WallAbove = 2.5f, WallX = 401.1f;
        private const float ContestantMaxX = 401.35f, PenInset = 0.5f;
        private readonly List<GameEntity> _walls = new List<GameEntity>();
        private bool _rangeUp, _heldYou, _heldArcher, _heldTarget;

        private const string FencePrefab = "european_castle_wall_fence_a";
        private const float FenceStep = 3.55f, FenceCenterX = -0.16f, FenceCenterY = -0.22f, FenceHalfLength = 1.92f, FenceTaller = 1.3f;
        private readonly List<GameEntity> _fence = new List<GameEntity>();

        private Team _you, _neb, _rest, _targetsTeam;
        private readonly List<Agent> _targets = new List<Agent>();
        private readonly Dictionary<Agent, Vec3> _spots = new Dictionary<Agent, Vec3>();
        private readonly Dictionary<Group, int> _score = new Dictionary<Group, int>();
        private bool _bloodbath, _counted;
        private float _time, _flee, _focusIn = -1f;

        protected override void Setup()
        {

            _panicking = false;
            _screamAt.Clear();
            _you = AddTeam(BattleSideEnum.Attacker, 0);
            _neb = AddTeam(BattleSideEnum.Attacker, 1);
            _rest = AddTeam(BattleSideEnum.Attacker, 2);
            _targetsTeam = AddTeam(BattleSideEnum.Defender, 7);
            Mission.PlayerTeam = _you;

            Try("the archery set", () => { foreach (GameEntity set in Mission.Scene.FindEntitiesWithTag(ArcherySetTag).ToList()) TakeOffTheSand(set); });

            Mission.Scene.SetAbilityOfFacesWithId(PenFaces, false);
            _rangeUp = true;
            Try("the fence", BuildFence);

            Vec2 side = new Vec2(0f, 1f);
            var roster = Roster(EntrantCount);
            for (int i = 0; i < roster.Count; i++)
            {
                var (who, group) = roster[i];
                Team team = group == Group.Player ? _you : group == Group.NebThree ? _neb : _rest;
                Vec3 at = OnSand(new Vec2(LineX, LineCenterY) + side * ((i - (roster.Count - 1) / 2f) * ArcherSpacing));
                Equipment eq = OwnArmor(who);
                ClearWeapons(eq);
                ClearHorse(eq);
                Give(eq, EquipmentIndex.Weapon0, BowId);
                Give(eq, EquipmentIndex.Weapon1, ArrowsId);
                Give(eq, EquipmentIndex.Weapon2, ArrowsId);
                Agent agent = Spawn(who, group, team, team.GetFormation(FormationClass.Ranged), at, Facing, eq, false);
                if (group == Group.Player) continue;
                _spots[agent] = at;
                HoldSpot(agent);
            }

            for (int i = 0; i < TargetCount; i++)
            {
                CharacterObject who = Pick(Servants);
                if (who == null) break;
                Equipment eq = (who.FirstCivilianEquipment ?? who.FirstBattleEquipment ?? new Equipment()).Clone(false);
                ClearWeapons(eq);
                ClearHorse(eq);
                Agent target = Mission.SpawnAgent(SotorGravemootMarket.WithBody(new AgentBuildData(new TaleWorlds.CampaignSystem.AgentOrigins.SimpleAgentOrigin(who))
                    .Team(_targetsTeam)
                    .InitialPosition(PenPoint())
                    .InitialDirection(-Facing)
                    .NoHorses(true)
                    .Equipment(eq)
                    .Controller(AgentControllerType.AI),

                    SotorGravemootMarket.YoungBody(who, eq, MBRandom.RandomInt(100000))));
                target.FadeIn();

                SotorMythicBaseMission.GiveBandActions(target, "_villager");

                target.SetWatchState(Agent.WatchState.Alarmed);
                _targets.Add(target);

                SotorPanicBehavior panic = SotorPanicBehavior.On(target);
                if (panic != null)
                {
                    panic.RunTo = PenPoint;
                    panic.Clamp = InThePen;
                    panic.Panic();
                    _byPanic.Add(target);
                }
            }

            foreach (Team team in new[] { _neb, _rest })
                team.GetFormation(FormationClass.Ranged).SetMovementOrder(MovementOrder.MovementOrderStop);
            Flee(true);
            SotorLog.Info($"Gravemoot archery: {Contestants.Count} archers on the line at x {LineX:0.0}, {_fence.Count} fence piece(s), "
                          + $"{_walls.Count} invisible wall(s), {_targets.Count} targets in the pen; faces {PenFaces} off.");
        }

        private void BuildFence()
        {
            Line(new Vec2(BarrierX, BarrierY0), new Vec2(BarrierX, BarrierY1), new Vec2(1f, 0f), new Vec2(WallX - BarrierX, 0f));
            Line(new Vec2(BarrierX, SouthWallY), new Vec2(EastWallX, SouthWallY), new Vec2(0f, 1f), Vec2.Zero);
            Line(new Vec2(BarrierX, NorthWallY), new Vec2(EastWallX, NorthWallY), new Vec2(0f, -1f), Vec2.Zero);
            Line(new Vec2(EastWallX, SouthWallY), new Vec2(EastWallX, NorthWallY), new Vec2(-1f, 0f), Vec2.Zero);
        }

        private void Line(Vec2 a, Vec2 b, Vec2 inward, Vec2 wallShift)
        {
            Wall(a, b, inward);
            Try("an invisible wall", () => InvisibleWall(a + wallShift, b + wallShift, WallPrefab));
            Try("an invisible wall for the AI", () => InvisibleWall(a + wallShift, b + wallShift, AiWallPrefab));
        }

        private void InvisibleWall(Vec2 a, Vec2 b, string prefab)
        {
            Vec2 along = (b - a).Normalized();
            float length = (b - a).Length;
            float low = float.MaxValue, high = float.MinValue;
            for (float t = 0f; t <= length; t += 1f)
            {
                Vec2 q = a + along * t;
                float h = Mission.Scene.GetGroundHeightAtPosition(new Vec3(q.x, q.y, 0f));
                low = MathF.Min(low, h);
                high = MathF.Max(high, h);
            }
            float bottom = low - WallBelow, top = high + WallAbove;
            Vec3 s = new Vec3(along.x, along.y, 0f), u = Vec3.Up;
            Vec3 f = Vec3.CrossProduct(u, s);
            Mat3 rotation = new Mat3(s, f, u);
            rotation.ApplyScaleLocal(new Vec3(length, WallThickness, top - bottom));
            Vec2 mid = (a + b) * 0.5f;
            Vec3 want = new Vec3(mid.x, mid.y, (bottom + top) * 0.5f);
            var frame = new MatrixFrame(rotation, want);
            GameEntity wall = GameEntity.Instantiate(Mission.Scene, prefab, frame, true);
            if (wall == null) return;

            Vec3 min = wall.GlobalBoxMin, max = wall.GlobalBoxMax;
            if ((max - min).Length > 0.5f && (max - min).Length < 1000f)
            {
                frame.origin += want - (min + max) * 0.5f;
                wall.SetGlobalFrame(frame);
            }
            _walls.Add(wall);
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (!_rangeUp || !IsActive || Over) return;
            foreach (Agent a in Contestants.Keys)
            {
                if (a == null || !a.IsActive() || a.Position.x <= ContestantMaxX) continue;
                float reached = a.Position.x;
                HoldAt(a, new Vec2(ContestantMaxX, a.Position.y));
                bool you = a == Agent.Main;
                if (you ? _heldYou : _heldArcher) continue;
                if (you) _heldYou = true;
                else _heldArcher = true;
                SotorLog.Info($"Gravemoot archery: {(you ? "you" : "an archer (" + a.Character?.StringId + ")")} reached the barrier (x {reached:0.00}); "
                              + "the invisible walls did not hold " + (you ? "you" : "them") + ", the round did.");
            }
            float x0 = BarrierX + 0.65f + PenInset, x1 = EastWallX - 0.65f - PenInset;
            float y0 = SouthWallY + 0.65f + PenInset, y1 = NorthWallY - 0.65f - PenInset;
            foreach (Agent t in _targets)
            {
                if (t == null || !t.IsActive()) continue;
                Vec3 p = t.Position;
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1) continue;
                HoldAt(t, new Vec2(Clamp(p.x, x0, x1), Clamp(p.y, y0, y1)));
                if (_heldTarget) continue;
                _heldTarget = true;
                SotorLog.Info($"Gravemoot archery: a target reached the pen's fence at ({p.x:0.00}, {p.y:0.00}); the round held it.");
            }
        }

        private void HoldAt(Agent agent, Vec2 at)
        {
            Vec3 back = new Vec3(at.x, at.y, 0f);
            back.z = Mission.Scene.GetGroundHeightAtPosition(back);
            agent.TeleportToPosition(back);
        }

        private void Wall(Vec2 a, Vec2 b, Vec2 inward)
        {
            Vec3 f = new Vec3(-inward.x, -inward.y, 0f), u = Vec3.Up;
            Vec3 level = Vec3.CrossProduct(f, u);
            float length = (b - a).Length;
            int count = MathF.Max(1, MathF.Ceiling(length / FenceStep));
            Vec2 along = (b - a).Normalized();
            for (int k = 0; k < count; k++)
            {
                Vec2 center = a + along * (length * (k + 0.5f) / count);
                Vec2 origin = center - level.AsVec2 * FenceCenterX - f.AsVec2 * FenceCenterY;
                float g0 = Ground(origin - level.AsVec2 * FenceHalfLength), g1 = Ground(origin + level.AsVec2 * FenceHalfLength);
                Vec3 s = (level + u * ((g1 - g0) / (2f * FenceHalfLength))).NormalizedCopy();
                Vec3 up = Vec3.CrossProduct(s, f);
                Mat3 rotation = new Mat3(s, f, up);
                rotation.ApplyScaleLocal(new Vec3(1f, 1f, FenceTaller));
                Vec3 p = new Vec3(origin.x, origin.y, (g0 + g1) * 0.5f);
                GameEntity piece = GameEntity.Instantiate(Mission.Scene, FencePrefab, new MatrixFrame(rotation, p), true);
                if (piece != null) _fence.Add(piece);
            }
        }

        private float Ground(Vec2 at) => Mission.Scene.GetGroundHeightAtPosition(new Vec3(at.x, at.y, 0f));

        protected override void ClearSand()
        {
            _rangeUp = false;
            Try("the pen's faces", () => Mission.Scene.SetAbilityOfFacesWithId(PenFaces, true));
            foreach (GameEntity piece in _fence.Concat(_walls)) Try("a fence piece", () => piece.Remove(0));
            _fence.Clear();
            _walls.Clear();
        }

        private Vec3 PenPoint() => OnSand(new Vec2(MBRandom.RandomFloatRanged(TargetMinX, TargetMaxX), MBRandom.RandomFloatRanged(TargetMinY, TargetMaxY)));

        private readonly HashSet<Agent> _byPanic = new HashSet<Agent>();

        private Vec3 InThePen(Vec3 p)
        {
            float x0 = BarrierX + 0.65f + PenInset, x1 = EastWallX - 0.65f - PenInset;
            float y0 = SouthWallY + 0.65f + PenInset, y1 = NorthWallY - 0.65f - PenInset;
            return new Vec3(Clamp(p.x, x0, x1), Clamp(p.y, y0, y1), p.z);
        }

        private void HoldSpot(Agent agent)
        {
            if (agent == null || !agent.IsActive() || !_spots.TryGetValue(agent, out Vec3 at)) return;
            WorldPosition spot = new WorldPosition(Mission.Scene, at);
            agent.SetScriptedPosition(ref spot, false);
        }

        protected override void Tick(float dt)
        {
            _time += dt;
            _flee -= dt;
            if (_flee <= 0f)
            {
                _flee = 2f;
                Flee(false);
            }
            if (_screamAt.Count > 0) Screams();
            if (_focusIn > 0f)
            {
                _focusIn -= dt;
                if (_focusIn <= 0f && Standing.Any(c => c.Value == Group.NebThree)) Announce("sotor_gmr_arch_focus");
            }
            if (_bloodbath)
            {
                _closeInIn -= dt;
                if (_closeInIn <= 0f)
                {
                    _closeInIn = CloseInEvery;
                    CloseIn();
                }
            }
            if (_time > RoundLimit) Decide("five minutes are up");
        }

        private const float CloseTo = 6f, CloseInEvery = 1f;
        private float _closeInIn;
        private bool _closeLogged;

        private void CloseIn()
        {
            Agent you = Agent.Main;
            if (you == null || !you.IsActive()) return;
            Vec2 at = you.Position.AsVec2;
            int running = 0;
            foreach (Agent a in _rest.ActiveAgents.ToList())
            {
                if (!Contestants.ContainsKey(a)) continue;
                Vec2 off = a.Position.AsVec2 - at;
                float d = off.Length;
                if (d <= CloseTo + 1f)
                {
                    a.DisableScriptedMovement();
                    continue;
                }
                Vec2 to = at + off * (CloseTo / d);
                if (to.x > ContestantMaxX - 0.3f) to.x = ContestantMaxX - 0.3f;
                WorldPosition spot = new WorldPosition(Mission.Scene, OnSand(to));
                a.SetScriptedPosition(ref spot, false, Agent.AIScriptedFrameFlags.NeverSlowDown);
                running++;
            }
            if (_closeLogged || running == 0) return;
            _closeLogged = true;
            SotorLog.Info($"Gravemoot archery: {running} archer(s) run in to {CloseTo:0} m of you to shoot.");
        }

        private bool _panicking;
        private ActionIndexCache[] _scared;
        private readonly Dictionary<Agent, (float At, float GiveUp)> _screamAt = new Dictionary<Agent, (float, float)>();

        protected override void OnGo()
        {
            _panicking = true;
            Flee(true);
        }

        private void Flee(bool all)
        {
            if (_panicking && _scared == null)
                _scared = new[] { ActionIndexCache.act_scared_reaction_1, ActionIndexCache.Create("act_scared_reaction_2") };
            float now = Mission.CurrentTime;
            foreach (Agent t in _targets)
            {
                if (t == null || !t.IsActive()) continue;
                if (_byPanic.Contains(t)) continue;
                if (!all && MBRandom.RandomFloat > 0.35f) continue;
                WorldPosition to = new WorldPosition(Mission.Scene, PenPoint());
                t.SetScriptedPosition(ref to, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.NeverSlowDown);
                if (!_panicking) continue;
                ActionIndexCache upper = t.GetCurrentAction(1);
                if (upper != _scared[0] && upper != _scared[1])
                    SotorPanicBehavior.Startle(t, _scared[MBRandom.RandomInt(_scared.Length)], MBRandom.RandomFloat * 0.3f);
                if ((all || MBRandom.RandomFloat < 0.25f) && !_screamAt.ContainsKey(t))
                {
                    float at = now + MBRandom.RandomFloat * SotorPanicBehavior.ScreamStagger;
                    _screamAt[t] = (at, at + SotorPanicBehavior.ScreamPatience);
                }
            }
        }

        private void Screams()
        {
            float now = Mission.CurrentTime;
            foreach (Agent t in _screamAt.Keys.ToList())
            {
                var (at, giveUp) = _screamAt[t];
                if (now < at) continue;
                if (!t.IsActive() || now > giveUp || SotorPanicBehavior.Scream(t, now)) _screamAt.Remove(t);
                else _screamAt[t] = (now + 0.3f + MBRandom.RandomFloat * 0.7f, giveUp);
            }
        }

        private int TargetsLeft => _targets.Count(t => t != null && t.IsActive());

        protected override void OnFallen(Agent fallen, Agent by, AgentState state)
        {

            if (_bloodbath && Contestants.TryGetValue(fallen, out Group down) && down == Group.Player)
            {
                _rest.SetIsEnemyOf(_targetsTeam, true);
                Formation f = _rest.GetFormation(FormationClass.Ranged);
                f.SetMovementOrder(MovementOrder.MovementOrderStop);
                f.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(Facing));
                foreach (Agent a in _spots.Keys.Where(a => a.Team == _rest).ToList()) HoldSpot(a);
            }
            bool target = _targets.Contains(fallen);
            bool contestant = Contestants.ContainsKey(fallen);
            if (!target && !contestant) return;
            Group? scorer = GroupOf(by);
            if (scorer.HasValue && (target || (contestant && Contestants[fallen] != scorer.Value)))
                _score[scorer.Value] = (_score.TryGetValue(scorer.Value, out int s) ? s : 0) + 1;
            if (!target) return;
            int left = _targets.Count(t => t != fallen && t != null && t.IsActive());
            if (!_bloodbath && left <= BloodbathAt) Bloodbath();

            if (left == 0) Decide("the last target fell");
        }

        private void Bloodbath()
        {
            _bloodbath = true;
            Try("the horn", () => SoundEvent.PlaySound2D(HornEvent));
            Announce("sotor_gmr_arch_bloodbath", CampaignBehaviors.SotorMentorHeroes.VeiledLichId);
            Announce("sotor_gmr_arch_fight");
            _rest.SetIsEnemyOf(_targetsTeam, false);
            _rest.SetIsEnemyOf(_you, true);
            int turned = 0;
            foreach (Agent a in _rest.ActiveAgents.ToList())
            {
                if (!Contestants.ContainsKey(a)) continue;
                a.DisableScriptedMovement();
                turned++;
            }
            Formation f = _rest.GetFormation(FormationClass.Ranged);
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            f.SetMovementOrder(MovementOrder.MovementOrderCharge);
            _focusIn = FocusDelay;
            SotorLog.Info($"Gravemoot archery: the bloodbath at {TargetsLeft} targets left (score {Score()}); {turned} archer(s) come at you.");
        }

        private string Score() => string.Join(", ", _score.Select(kv => kv.Key + " " + kv.Value));

        private void Decide(string why)
        {
            int best = _score.Count > 0 ? _score.Values.Max() : 0;
            var leaders = _score.Where(kv => kv.Value == best && best > 0).Select(kv => kv.Key).ToList();

            Group winner = leaders.Count == 1 ? leaders[0]
                : leaders.Contains(Group.NebThree) ? Group.NebThree
                : leaders.Contains(Group.Player) ? Group.Player
                : leaders.Count > 0 ? leaders[0] : Group.Other;
            if (leaders.Count > 1) SotorLog.Info($"Gravemoot archery: a tie at {best} ({string.Join(", ", leaders)}); it goes to {winner}.");
            string line = winner == Group.Player ? "sotor_gmr_arch_win_you" : winner == Group.NebThree ? "sotor_gmr_arch_win_neb" : "sotor_gmr_arch_win_vash";
            Finish(line, $"{why}; {winner} won (score {Score()})");
        }

        protected override void DecideOnSkip()
        {
            var standing = Standing.Where(c => c.Value != Group.Player).Select(c => c.Value).ToList();
            int left = TargetsLeft;
            if (standing.Count > 0)
                for (int i = 0; i < left; i++)
                {
                    Group g = standing[MBRandom.RandomInt(standing.Count)];
                    _score[g] = (_score.TryGetValue(g, out int s) ? s : 0) + 1;
                }
            Decide("skipped");
        }
    }
}
