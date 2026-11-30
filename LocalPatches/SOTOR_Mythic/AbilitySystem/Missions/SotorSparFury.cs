using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem.StatusEffects;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorSparFury
    {
        private const float Reach = 4f, Seconds = 6f, Cooldown = 10f, StatusSeconds = 2.1f;

        private readonly Agent _who, _foe;
        private readonly string _where;
        private float _until = -1f, _readyAt, _next;
        private bool _ended;
        private readonly MBList<Agent> _near = new MBList<Agent>();

        private static Mission _mission;
        private static readonly Dictionary<Agent, SotorSparFury> _byAgent = new Dictionary<Agent, SotorSparFury>();

        private SotorSparFury(Agent who, Agent foe, string where)
        {
            _who = who;
            _foe = foe;
            _where = where;
        }

        private static void Sync()
        {
            if (_mission == Mission.Current) return;
            _mission = Mission.Current;
            _byAgent.Clear();
        }

        public static SotorSparFury Give(Agent who, Agent foe, string where) => Make(who, foe, where);

        public static SotorSparFury GiveInBattle(Agent who, string where) => Make(who, null, where);

        private static SotorSparFury Make(Agent who, Agent foe, string where)
        {
            if (who == null || !who.IsActive()) return null;
            Sync();
            var fury = new SotorSparFury(who, foe, where);
            _byAgent[who] = fury;
            SotorLog.Info($"Rowan's Red Fury ({where}): lights within {Reach:0} m of {(foe != null ? "you" : "an enemy")}; melee damage "
                          + $"+{SotorRedFury.DamageFor(who) * 100f:0}%, {(Avatar ? "ward" : "melee resistance")} {SotorRedFury.ResistFor(who) * 100f:0}%; "
                          + $"your upgrades: Dread Knight {DreadKnight}, Avatar of Death {Avatar}, Doom Rider {DoomRider}.");
            return fury;
        }

        public static SotorSparFury For(Agent who)
        {
            if (who == null || Mission.Current == null) return null;
            Sync();
            return _byAgent.TryGetValue(who, out SotorSparFury fury) ? fury : null;
        }

        public static bool IsBurning(Agent who)
        {
            SotorSparFury fury = For(who);
            return fury != null && !fury._ended && Mission.Current != null && Mission.Current.CurrentTime < fury._until;
        }

        private static bool DreadKnight => SafeUpgrade(SotorVampireUpgrades.DreadKnight);
        private static bool Avatar => SafeUpgrade(SotorVampireUpgrades.AvatarOfDeath);
        private static bool DoomRider => SafeUpgrade(SotorVampireUpgrades.DoomRider);

        private static bool SafeUpgrade(Func<TaleWorlds.CampaignSystem.Hero, bool> upgrade)
        {
            try { return TaleWorlds.CampaignSystem.Hero.MainHero != null && upgrade(TaleWorlds.CampaignSystem.Hero.MainHero); }
            catch { return false; }
        }

        private string ResistStatus => Avatar ? SotorVampireUpgrades.WardStatusId : SotorRedFury.ResistStatusId;

        public void Tick(Mission mission)
        {
            if (_ended || mission == null || _who == null || !_who.IsActive()) return;

            if (_who.Team == null) return;
            float now = mission.CurrentTime;
            if (now < _next) return;
            _next = now + 1f;
            try
            {
                if (now >= _until)
                {
                    if (_until > 0f && _readyAt < _until)
                    {
                        _readyAt = _until + Cooldown;
                        SotorLog.Debug($"Rowan's Red Fury ({_where}): it cools ({Cooldown:0} s).");
                    }
                    if (now < _readyAt || !FoeNear(mission)) return;
                    _until = now + Seconds;
                    SotorLog.Debug($"Rowan's Red Fury ({_where}): it burns.");
                }
                var effects = _who.GetComponent<StatusEffectComponent>();
                if (effects == null) return;
                effects.RunStatusEffect(SotorRedFury.DamageStatusId, _who, StatusSeconds, false);
                effects.RunStatusEffect(ResistStatus, _who, StatusSeconds, false);
                if (Avatar) effects.RunStatusEffect(SotorVampireUpgrades.SwingStatusId, _who, StatusSeconds, false);
                if (DoomRider) ShareWithAllies(mission);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rowan's Red Fury ({_where}): the tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
                _next = now + 30f;
            }
        }

        private bool FoeNear(Mission mission)
        {
            if (_foe != null) return _foe.IsActive() && _foe.Position.DistanceSquared(_who.Position) <= Reach * Reach;
            _near.Clear();
            var found = mission.GetNearbyEnemyAgents(_who.Position.AsVec2, Reach, _who.Team, _near);
            if (found == null) return false;
            foreach (Agent a in found)
                if (a != null && a.IsActive() && a.IsHuman) return true;
            return false;
        }

        private void ShareWithAllies(Mission mission)
        {
            if (_who.Team == null) return;
            _near.Clear();
            foreach (Agent a in mission.GetNearbyAllyAgents(_who.Position.AsVec2, SotorVampireUpgrades.SpreadRadius, _who.Team, _near))
            {
                if (a == null || a == _who || !a.IsActive() || !a.IsHuman || a.IsMainAgent) continue;
                var theirs = a.GetComponent<StatusEffectComponent>();
                if (theirs == null) continue;
                theirs.RunStatusEffect(SotorRedFury.DamageStatusId, _who, StatusSeconds, false);
                theirs.RunStatusEffect(ResistStatus, _who, StatusSeconds, false);
            }
        }

        public void OnAgentRemoved(Agent affected, Agent affector, AgentState state)
        {
            if (_ended || affector == null || affector != _who || affected == null || !affected.IsHuman) return;
            if (state != AgentState.Killed && state != AgentState.Unconscious) return;
            Mission mission = Mission.Current;
            if (mission == null || mission.CurrentTime >= _until || !DreadKnight) return;
            _until += SotorVampireUpgrades.DreadKnightSeconds;
        }

        public void End()
        {
            if (_ended) return;
            _ended = true;
            try
            {
                var effects = _who?.GetComponent<StatusEffectComponent>();
                effects?.ExpireStatusEffect(SotorRedFury.DamageStatusId);
                effects?.ExpireStatusEffect(SotorRedFury.ResistStatusId);
                effects?.ExpireStatusEffect(SotorVampireUpgrades.WardStatusId);
                effects?.ExpireStatusEffect(SotorVampireUpgrades.SwingStatusId);
            }
            catch
            {

            }
            SotorLog.Info($"Rowan's Red Fury ({_where}): over; it goes out.");
        }
    }
}
