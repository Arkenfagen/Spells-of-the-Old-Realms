using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Missions.AgentBehaviors;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorStealthRules : MissionLogic
    {
        private const float NearAlarmed = 20f, FarFromPlayer = 40f, WitnessSight = 40f, WitnessHear = 20f, SneakHear = 3f;
        private const int AlarmCount = 3;
        private const string HornSound = "event:/ui/mission/horns/retreat";

        private readonly string _where;
        private readonly HashSet<Agent> _watchers = new HashSet<Agent>();
        private readonly HashSet<Agent> _witnesses = new HashSet<Agent>();
        private readonly List<Agent> _bodies = new List<Agent>();
        private static readonly MBList<GameEntity> NoLighting = new MBList<GameEntity>();
        private int _alarmed;
        private bool _mist;

        public bool GeneralAlarm { get; private set; }
        public event Action OnGeneralAlarm;

        public SotorStealthRules(string where)
        {
            _where = where;
        }

        public void AddWatcher(Agent a)
        {
            if (a != null && a.IsHuman && !a.IsMainAgent) _watchers.Add(a);
        }

        public bool IsWatcher(Agent a) => a != null && _watchers.Contains(a);

        public IEnumerable<Agent> Watchers => _watchers.Where(a => a != null && a.IsActive());

        internal const float TownsfolkReach = 25f;
        private readonly HashSet<Agent> _townsfolk = new HashSet<Agent>();

        public bool IsTownsfolk(Agent a) => a != null && _townsfolk.Contains(a);

        public IEnumerable<Agent> Fighters => Watchers.Where(a => !_townsfolk.Contains(a));

        public bool AddTownsfolk(Agent a, Team hostile)
        {

            if (a == null || !a.IsHuman || a.IsMainAgent || a.Age < 18f) return false;
            try
            {
                if (hostile != null && a.Team != hostile) a.SetTeam(hostile, true);
                CampaignAgentComponent c = a.GetComponent<CampaignAgentComponent>();
                if (c == null) return false;
                AgentNavigator nav = c.AgentNavigator ?? c.CreateAgentNavigator();
                if (nav.GetBehaviorGroup<DailyBehaviorGroup>() == null) nav.AddBehaviorGroup<DailyBehaviorGroup>();
                AlarmedBehaviorGroup alarmed = nav.GetBehaviorGroup<AlarmedBehaviorGroup>() ?? nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
                if (alarmed.GetBehavior<FleeBehavior>() != null) alarmed.RemoveBehavior<FleeBehavior>();
                if (alarmed.GetBehavior<FightBehavior>() != null) alarmed.RemoveBehavior<FightBehavior>();
                if (alarmed.GetBehavior<CautiousBehavior>() != null) alarmed.RemoveBehavior<CautiousBehavior>();
                SotorPanicBehavior p = alarmed.GetBehavior<SotorPanicBehavior>() ?? alarmed.AddBehavior<SotorPanicBehavior>();
                Agent civ = a;
                p.Reach = TownsfolkReach;
                p.Killer = (pos, reach) =>
                {
                    Agent me = Agent.Main;
                    return civ.IsAlarmed() && me != null && me.IsActive() && me.Position.Distance(pos) <= reach ? me : null;
                };

                a.SetAgentFlags((a.GetAgentFlags() | (AgentFlag)0x10000 | (AgentFlag)0x4000) & ~AgentFlag.CanAttack);
                _townsfolk.Add(a);
                AddWatcher(a);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: {a.Name} could not keep watch as a townsperson ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private static AlarmedBehaviorGroup Group(Agent a)
        {
            try { return a?.GetComponent<CampaignAgentComponent>()?.AgentNavigator?.GetBehaviorGroup<AlarmedBehaviorGroup>(); }
            catch { return null; }
        }

        public void Aggro(Agent a, bool insta) => Aggro(a, insta, true);

        public void Aggro(Agent a, bool insta, bool forGood)
        {
            if (a == null || !a.IsActive() || Agent.Main == null || !Agent.Main.IsActive()) return;
            try
            {
                AlarmedBehaviorGroup g = Group(a);
                if (g == null) return;
                g.DisableCalmDown = forGood;
                WorldPosition you = Agent.Main.GetWorldPosition();
                g.AddAlarmFactor(2f, in you);
                if (insta) a.SetAlarmState((Agent.AIStateFlag)3);
                else a.SetAILastSuspiciousPosition(you, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: a watcher could not be alarmed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public void RaiseAlarmNow() => RaiseGeneralAlarm(null);

        public bool KeepWide { get; set; } = true;

        private void RaiseGeneralAlarm(Agent by)
        {
            if (GeneralAlarm || !KeepWide) return;
            GeneralAlarm = true;

            try
            {
                TaleWorlds.Localization.TextObject shout = SotorText.GetObject("sotor_vp2_st_intruders");
                MBInformationManager.AddQuickInformation(shout, 0, by?.Character, null, HornSound);
                if (by?.Character is TaleWorlds.CampaignSystem.CharacterObject c) CampaignBehaviors.SotorVoiceActingCompat.Speak(null, c, shout.ToString());
            }
            catch { }
            foreach (Agent w in Watchers.ToList()) if (!w.IsAlarmed()) Aggro(w, true);
            SotorLog.Info($"{_where}: the alarm is raised ({_alarmed} watcher(s) alarmed{(by != null ? $", last {by.Name}" : "")}); every watcher is hostile now.");
            try { OnGeneralAlarm?.Invoke(); }
            catch (Exception ex) { SotorLog.Warn($"{_where}: the alarm's handler failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private bool Sees(Agent watcher, Agent other)
        {
            try
            {
                AlarmedBehaviorGroup g = Group(watcher);
                if (g == null || other == null) return false;
                bool corpse = false, enemy = false;
                return g.GetVisualFactor(watcher.LookDirection, other, NoLighting, ref corpse, ref enemy) > 0.3f;
            }
            catch { return false; }
        }

        public override void OnAgentAlarmedStateChanged(Agent agent, Agent.AIStateFlag flag)
        {
            base.OnAgentAlarmedStateChanged(agent, flag);
            if (agent == null || agent.IsMainAgent || !IsWatcher(agent) || !agent.IsActive()) return;
            try
            {
                int state = (int)flag;
                if (state == 1 && !GeneralAlarm && !IsTownsfolk(agent))
                {

                    foreach (Agent body in _bodies)
                    {
                        if (body == null || !Sees(agent, body)) continue;
                        _witnesses.Add(agent);
                        Investigate(agent, body);
                        break;
                    }
                }
                else if (state == 3)
                {
                    _alarmed++;
                    Agent me = Agent.Main;
                    foreach (Agent w in Watchers.ToList())
                    {
                        if (w == agent || w.IsAlarmed() || me == null) continue;

                        if (w.Position.Distance(me.Position) <= FarFromPlayer && w.Position.Distance(agent.Position) <= NearAlarmed) Aggro(w, true, GeneralAlarm);
                    }

                    StartSpotted(agent);
                }
                else if (state == 0 && _witnesses.Remove(agent))
                {

                    foreach (Agent w in Watchers.ToList())
                        if (w != agent && !w.IsAlarmed() && w.Position.Distance(agent.Position) <= NearAlarmed) Aggro(w, false, GeneralAlarm);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: an alarm change failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (affectorAgent == null || !affectorAgent.IsMainAgent || affectedAgent == null || !affectedAgent.IsAIControlled) return;
            if (affectedAgent.Health > 0f) return;
            try
            {
                bool clean = attackCollisionData.IsSneakAttack
                             || attackCollisionData.IsMissile && ((int)attackCollisionData.VictimHitBodyPart == 0 || (int)attackCollisionData.VictimHitBodyPart == 1);
                float hear = clean ? SneakHear : WitnessHear;
                foreach (Agent w in Watchers.ToList())
                {
                    if (w == affectedAgent || w.IsAlarmed()) continue;
                    float d = w.Position.Distance(affectedAgent.Position);
                    if (d > WitnessSight) continue;
                    if (Sees(w, affectedAgent) || d <= hear)
                    {
                        Aggro(w, false, GeneralAlarm);
                        _witnesses.Add(w);
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the witnesses of a kill were not found ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (affectedAgent == null || !affectedAgent.IsHuman || affectedAgent.IsMainAgent) return;

            if ((agentState == AgentState.Killed || agentState == AgentState.Unconscious) && (IsWatcher(affectedAgent) || affectorAgent == Agent.Main))
                _bodies.Add(affectedAgent);
            _watchers.Remove(affectedAgent);
            _witnesses.Remove(affectedAgent);
            _townsfolk.Remove(affectedAgent);
        }

        public bool Hushed { get; set; }

        private const float Arrived = 3f, LookFor = 15f, GiveUpAfter = 35f;
        private readonly Dictionary<Agent, (Vec3 at, float since, float arrivedAt)> _looking = new Dictionary<Agent, (Vec3, float, float)>();

        private void Investigate(Agent watcher, Agent body)
        {
            if (watcher == null || body == null || _looking.ContainsKey(watcher)) return;
            Vec3 at = body.Position;
            _looking[watcher] = (at, Mission.CurrentTime, -1f);
            try
            {
                AlarmedBehaviorGroup g = Group(watcher);
                WorldPosition there = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                g?.AddAlarmFactor(1f, in there);
                watcher.SetAILastSuspiciousPosition(there, true);
            }
            catch { }
            SotorLog.Info($"{_where}: {watcher.Name} has seen a body {watcher.Position.Distance(at):0} m off and goes to look.");
        }

        private void TickLooking()
        {
            if (_looking.Count == 0 || GeneralAlarm) { _looking.Clear(); return; }
            float now = Mission.CurrentTime;
            foreach (var kv in _looking.ToList())
            {
                Agent w = kv.Key;
                var (at, since, arrivedAt) = kv.Value;
                if (w == null || !w.IsActive()) { _looking.Remove(w); SotorLog.Info($"{_where}: the one going to look at a body is down; no alarm from him."); continue; }
                if (arrivedAt < 0f)
                {
                    if (w.Position.Distance(at) <= Arrived) { _looking[w] = (at, since, now); SotorLog.Info($"{_where}: {w.Name} stands over the body, looking around."); }
                    else if (now - since > GiveUpAfter) { _looking.Remove(w); RaiseGeneralAlarm(w); }
                    continue;
                }
                if (now - arrivedAt < LookFor) continue;
                _looking.Remove(w);
                RaiseGeneralAlarm(w);
            }
        }

        internal const float SpottedFor = 15f;
        private float _spottedAt = -1f;

        internal float SpottedElapsed => _spottedAt < 0f || Mission == null ? -1f : Mission.CurrentTime - _spottedAt;

        private void StartSpotted(Agent by)
        {
            if (GeneralAlarm || !KeepWide || _spottedAt >= 0f) return;
            _spottedAt = Mission.CurrentTime;
            SotorLog.Info($"{_where}: you are spotted{(by != null ? $" by {by.Name}" : "")}; {SpottedFor:0} s before the alarm.");
        }

        private void TickSpotted()
        {
            if (_spottedAt < 0f) return;
            if (GeneralAlarm || !KeepWide) { _spottedAt = -1f; return; }
            bool anyAlarmed = Watchers.Any(w => w.IsAlarmed());
            if (!anyAlarmed)
            {
                _spottedAt = -1f;
                _alarmed = 0;
                SotorLog.Info($"{_where}: no watcher is alarmed any more; the countdown is cleared.");
                return;
            }
            if (Mission.CurrentTime - _spottedAt < SpottedFor) return;
            _spottedAt = -1f;
            RaiseGeneralAlarm(Fighters.FirstOrDefault(w => w.IsAlarmed()) ?? Watchers.FirstOrDefault(w => w.IsAlarmed()));
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try { TickSpotted(); }
            catch (Exception ex) { SotorLog.Warn($"{_where}: the spotted countdown failed harmlessly ({ex.GetType().Name}): {ex.Message}"); }
            try { TickLooking(); }
            catch (Exception ex) { SotorLog.Warn($"{_where}: a look at a body failed harmlessly ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                Agent me = Agent.Main;
                bool mist = (me != null && me.IsActive() && SotorMistFormScript.IsInMist(me)) || Hushed;
                if (mist == _mist) return;
                _mist = mist;
                foreach (Agent w in Watchers)
                {
                    AlarmedBehaviorGroup g = Group(w);
                    if (g != null) g.DoNotIncreaseAlarmFactorDueToSeeingOrHearingTheEnemy = mist;
                }
                SotorLog.Info($"{_where}: you {(mist ? (Hushed ? "are unseen (a scripted moment)" : "become mist; the watchers cannot see or hear you") : "can be seen again")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the mist's cover failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void MakeWatcher(Agent a)
        {
            if (a == null) return;
            CampaignAgentComponent c = a.GetComponent<CampaignAgentComponent>();
            if (c == null) return;
            AgentNavigator nav = c.AgentNavigator ?? c.CreateAgentNavigator();
            if (nav.GetBehaviorGroup<DailyBehaviorGroup>() == null) nav.AddBehaviorGroup<DailyBehaviorGroup>();
            if (nav.GetBehaviorGroup<InterruptingBehaviorGroup>() == null) nav.AddBehaviorGroup<InterruptingBehaviorGroup>();
            if (nav.GetBehaviorGroup<AlarmedBehaviorGroup>() == null) nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
            AlarmedBehaviorGroup alarmed = nav.GetBehaviorGroup<AlarmedBehaviorGroup>();
            if (alarmed.GetBehavior<FleeBehavior>() != null) alarmed.RemoveBehavior<FleeBehavior>();
            if (alarmed.GetBehavior<CautiousBehavior>() == null) alarmed.AddBehavior<CautiousBehavior>();
            if (alarmed.GetBehavior<FightBehavior>() == null) alarmed.AddBehavior<FightBehavior>();
            a.SetAgentFlags(a.GetAgentFlags() | (AgentFlag)0x10000);
        }
    }
}
