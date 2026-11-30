using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SandBox;
using SandBox.Missions.AgentBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorGarrisonCall
    {
        internal struct Numbers
        {
            public int First, Burst, MostAlive, Least, Most;
            public float Every, Near, Far;
        }

        internal static readonly Numbers Streets = new Numbers { First = 3, Burst = 2, MostAlive = 12, Least = 8, Most = 30, Every = 12f, Near = 18f, Far = 40f };
        internal static readonly Numbers Hall = new Numbers { First = 2, Burst = 2, MostAlive = 4, Least = 4, Most = 8, Every = 15f, Near = 7f, Far = 30f };

        private const float SameLevel = 6f, ReAggroEvery = 4f, Wide = 1.8f;
        private const int RingTries = 24;

        private readonly Mission _mission;
        private readonly string _where;
        private readonly Numbers _n;
        private readonly Settlement _settlement;
        private readonly Team _hostile;
        private readonly SotorStealthRules _rules;
        private readonly List<Agent> _called = new List<Agent>();
        private List<CharacterObject> _pool;
        private List<Vec3> _spots;
        private int _total, _came;
        private float _next, _reAggro;
        private bool _on, _done;
        private static MBActionSet? _actions;

        internal SotorGarrisonCall(Mission mission, string where, Numbers n, Settlement settlement, Team hostile, SotorStealthRules rules)
        {
            _mission = mission;
            _where = where;
            _n = n;
            _settlement = settlement;
            _hostile = hostile;
            _rules = rules;
        }

        internal bool On => _on;

        internal void Start()
        {
            if (_on || _done) return;
            _on = true;
            _pool = Pool();
            _total = Math.Max(_n.Least, Math.Min(_n.Most, _pool.Count));
            if (_pool.Count == 0) _pool = CultureLine();
            _next = _mission.CurrentTime;
            SotorLog.Info($"{_where}: the garrison is called out ({_total} men will come, {_n.First} at once then {_n.Burst} every {_n.Every:0} s, "
                          + $"{_n.MostAlive} at most at a time; from a pool of {_pool.Count}).");
        }

        internal void Tick()
        {
            if (!_on || _done) return;
            Agent me = Agent.Main;
            if (me == null || !me.IsActive()) return;
            float now = _mission.CurrentTime;
            try
            {
                if (now >= _reAggro)
                {
                    _reAggro = now + ReAggroEvery;
                    foreach (Agent a in _called) if (a != null && a.IsActive()) _rules?.Aggro(a, true);
                }
                if (now < _next) return;
                _next = now + _n.Every;
                _called.RemoveAll(a => a == null || !a.IsActive());
                int room = _n.MostAlive - _called.Count;
                int left = _total - _came;
                if (left <= 0)
                {
                    _done = true;
                    SotorLog.Info($"{_where}: the garrison's last man has come ({_came} in all).");
                    return;
                }
                if (room <= 0 || _pool.Count == 0) return;
                int n = Math.Min(Math.Min(room, left), _came == 0 ? _n.First : _n.Burst);
                int made = Call(n, me.Position);
                _came += made;
                SotorLog.Info($"{_where}: {made} more of the garrison come ({_came} of {_total}, {_called.Count} up).");
            }
            catch (Exception ex)
            {
                _done = true;
                SotorLog.Warn($"{_where}: calling the garrison failed ({ex.GetType().Name}): {ex.Message}; no more come.");
            }
        }

        private int Call(int n, Vec3 you)
        {
            List<Vec3> from = Around(you, _n.Far);
            if (from.Count < 3) from = Around(you, _n.Far * Wide);
            if (from.Count == 0)
            {
                SotorLog.Info($"{_where}: no place for the garrison to come from near you; trying again shortly.");
                return 0;
            }
            int made = 0;
            for (int i = 0; i < n; i++)
            {
                Vec3 at = from[MBRandom.RandomInt(from.Count)];
                CharacterObject troop = _pool[MBRandom.RandomInt(_pool.Count)];
                Agent a = Spawn(troop, at, you);
                if (a == null) continue;
                _called.Add(a);
                made++;
            }
            return made;
        }

        private Agent Spawn(CharacterObject troop, Vec3 at, Vec3 you)
        {
            try
            {
                Vec2 face = (you - at).AsVec2;
                face = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
                Agent a = _mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(troop))
                    .Team(_hostile).InitialPosition(at + new Vec3(0f, 0f, 0.3f)).InitialDirection(face)
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
                if (a == null) return null;
                a.FadeIn();
                AgentNavigator nav = a.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator();
                if (nav != null)
                {
                    nav.AddBehaviorGroup<DailyBehaviorGroup>();
                    nav.AddBehaviorGroup<InterruptingBehaviorGroup>();
                    nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
                    nav.GetBehaviorGroup<DailyBehaviorGroup>().AddBehavior<SotorRouteBehavior>().SetRoute(new[] { at }, false, face);
                }
                if (_actions == null) _actions = MBGlobals.GetActionSet("as_human_hideout_bandit");
                AnimationSystemData anim = a.Monster.FillAnimationSystemData(_actions.Value, troop.GetStepSize(), false);
                a.SetActionSet(ref anim);
                SotorStealthRules.MakeWatcher(a);
                _rules?.AddWatcher(a);
                _rules?.Aggro(a, true);
                return a;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: a garrison man could not be made ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private List<Vec3> Spots()
        {
            if (_spots != null) return _spots;
            var all = new List<Vec3>();
            try
            {
                var entities = new List<GameEntity>();
                _mission.Scene.GetEntities(ref entities);
                foreach (GameEntity e in entities)
                {
                    if (e == null) continue;
                    string[] names = SotorTownMassacre.MarkerNames(e);
                    if (!names.Any(x => x.IndexOf("guard", StringComparison.OrdinalIgnoreCase) >= 0 || x == "npc_common" || x == "npc_wait"
                                        || x.StartsWith("sp_npc", StringComparison.Ordinal) || x.StartsWith("spawnpoint_", StringComparison.Ordinal)))
                        continue;
                    Vec3 p = Ground(e.GetGlobalFrame().origin);
                    if (OnNavMesh(p)) all.Add(p);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the garrison's spots could not be read ({ex.GetType().Name}): {ex.Message}");
            }
            _spots = all;
            SotorLog.Info($"{_where}: {_spots.Count} spot(s) the garrison can come from.");
            return _spots;
        }

        private List<Vec3> Around(Vec3 you, float far)
        {
            var near = Spots().Where(p => { float d = p.Distance(you); return d >= _n.Near && d <= far && Math.Abs(p.z - you.z) <= SameLevel; }).ToList();
            for (int k = 0; k < RingTries; k++)
            {
                float ang = MBRandom.RandomFloat * MathF.PI * 2f, r = _n.Near + MBRandom.RandomFloat * (far - _n.Near);
                Vec3 p = Ground(new Vec3(you.x + MathF.Cos(ang) * r, you.y + MathF.Sin(ang) * r, you.z));
                if (Math.Abs(p.z - you.z) <= SameLevel && OnNavMesh(p)) near.Add(p);
            }
            return near;
        }

        private Vec3 Ground(Vec3 p)
        {
            Vec3 g = new WorldPosition(_mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 0.6f), false).GetGroundVec3();
            return g.IsValid && Math.Abs(g.z - p.z) < 2f ? g : p;
        }

        private bool OnNavMesh(Vec3 p)
        {
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            _mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            return r.IsValid();
        }

        private List<CharacterObject> Pool()
        {
            var pool = new List<CharacterObject>();
            try
            {
                TroopRoster roster = _settlement?.Town?.GarrisonParty?.MemberRoster;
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
                SotorLog.Warn($"{_where}: the garrison could not be read ({ex.GetType().Name}): {ex.Message}");
            }
            return pool;
        }

        private List<CharacterObject> CultureLine()
        {
            var line = new List<CharacterObject>();
            try
            {
                CultureObject culture = _settlement?.Culture ?? _settlement?.OwnerClan?.Culture;
                if (culture?.BasicTroop != null)
                    line.AddRange(CharacterHelper.GetTroopTree(culture.BasicTroop, 2f, 4f).Where(t => t != null && !t.IsHero));
                if (line.Count == 0 && culture?.BasicTroop != null) line.Add(culture.BasicTroop);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the culture's line could not be read ({ex.GetType().Name}): {ex.Message}");
            }
            return line;
        }
    }
}
