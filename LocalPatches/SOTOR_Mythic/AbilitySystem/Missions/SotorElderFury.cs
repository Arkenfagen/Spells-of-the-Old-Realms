using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.StatusEffects;
using SOTOR.Extensions;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorElderFury
    {
        private const float FuryReach = 4f, FurySeconds = 6f, Cooldown = 10f, StatusSeconds = 2.1f;
        private const string LeechTrait = "vc_enchant_drinker_blood";

        private readonly Agent _elder;
        private float _until = -1f, _readyAt, _next;
        private readonly TaleWorlds.Library.MBList<Agent> _near = new TaleWorlds.Library.MBList<Agent>();

        private SotorElderFury(Agent elder)
        {
            _elder = elder;
        }

        private static Mission _mission;
        private static readonly Dictionary<Agent, SotorElderFury> _byAgent = new Dictionary<Agent, SotorElderFury>();

        public static SotorElderFury For(Agent elder)
        {
            if (elder == null || Mission.Current == null) return null;
            if (_mission != Mission.Current) { _mission = Mission.Current; _byAgent.Clear(); }
            return _byAgent.TryGetValue(elder, out SotorElderFury fury) ? fury : null;
        }

        public static SotorElderFury Empower(Agent elder, string where)
        {
            if (elder == null || !elder.IsActive()) return null;
            SotorElderFury had = For(elder);
            if (had != null) return had;
            var fury = new SotorElderFury(elder);
            _byAgent[elder] = fury;
            string leech = fury.Leech();
            SotorLog.Info($"Elder in battle ({where}): Red Fury with Dread Knight, Avatar of Death and Doom Rider (lights within {FuryReach:0} m of an enemy); {leech}.");
            return fury;
        }

        private string Leech()
        {
            try
            {
                var component = _elder.GetComponent<Items.SotorItemTraitAgentComponent>();
                if (component == null) return "no life leech (no enchantment component)";
                var trait = Items.SotorItemTraitManager.GetTrait(LeechTrait);
                if (trait == null) return $"no life leech ({LeechTrait} not found)";
                for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                {
                    var item = _elder.Equipment[slot];
                    if (item.IsEmpty || item.Item == null || item.CurrentUsageItem == null || !item.CurrentUsageItem.IsMeleeWeapon || item.CurrentUsageItem.IsShield) continue;
                    component.AddTraitToWeapon(item.Item, trait, 100000f);
                    return $"life leech on his {item.Item.Name}";
                }
                return "no life leech (no melee weapon)";
            }
            catch (Exception ex)
            {
                return $"no life leech ({ex.GetType().Name}: {ex.Message})";
            }
        }

        private bool Burning(float now) => now < _until;

        public void Tick(Mission mission)
        {
            if (mission == null || _elder == null || !_elder.IsActive()) return;

            if (_elder.Team == null) return;
            float now = mission.CurrentTime;
            if (now < _next) return;
            _next = now + 1f;
            try
            {
                if (!Burning(now))
                {
                    if (_until > 0f && now >= _until && _readyAt < _until)
                    {
                        _readyAt = _until + Cooldown;
                        SotorLog.Debug($"Elder in battle: his Red Fury cools ({Cooldown:0} s).");
                    }
                    if (now < _readyAt || !EnemyWithin(mission, FuryReach)) return;
                    _until = now + FurySeconds;
                    SotorLog.Debug($"Elder in battle: his Red Fury burns (melee damage +{SotorRedFury.DamageFor(_elder) * 100f:0}%, ward {SotorRedFury.ResistFor(_elder) * 100f:0}%).");
                }
                var effects = _elder.GetComponent<StatusEffectComponent>();
                if (effects == null) return;
                effects.RunStatusEffect(SotorRedFury.DamageStatusId, _elder, StatusSeconds, false);
                effects.RunStatusEffect(SotorVampireUpgrades.WardStatusId, _elder, StatusSeconds, false);
                effects.RunStatusEffect(SotorVampireUpgrades.SwingStatusId, _elder, StatusSeconds, false);

                _near.Clear();
                foreach (Agent a in mission.GetNearbyAllyAgents(_elder.Position.AsVec2, SotorVampireUpgrades.SpreadRadius, _elder.Team, _near))
                {
                    if (a == null || a == _elder || !a.IsActive() || !a.IsHuman || a.IsMainAgent) continue;
                    var theirs = a.GetComponent<StatusEffectComponent>();
                    if (theirs == null) continue;
                    theirs.RunStatusEffect(SotorRedFury.DamageStatusId, _elder, StatusSeconds, false);
                    theirs.RunStatusEffect(SotorVampireUpgrades.WardStatusId, _elder, StatusSeconds, false);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Elder in battle: his fury's tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
                _next = now + 30f;
            }
        }

        public void OnAgentRemoved(Agent affected, Agent affector, AgentState state)
        {
            if (affector == null || affector != _elder || affected == null || !affected.IsHuman) return;
            if (state != AgentState.Killed && state != AgentState.Unconscious) return;
            Mission mission = Mission.Current;
            if (mission == null || !Burning(mission.CurrentTime)) return;
            _until += SotorVampireUpgrades.DreadKnightSeconds;
        }

        private bool EnemyWithin(Mission mission, float reach)
        {
            _near.Clear();
            var found = mission.GetNearbyEnemyAgents(_elder.Position.AsVec2, reach, _elder.Team, _near);
            return found != null && found.Any(a => a != null && a.IsActive() && a.IsHuman);
        }
    }
}
