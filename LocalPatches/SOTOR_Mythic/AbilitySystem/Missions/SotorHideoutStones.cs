using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Missions.MissionLogics.Hideout;
using SOTOR.CampaignBehaviors;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorHideoutStones : MissionLogic
    {
        private const string PlayerOnlyPilePrefab = "stone_pile_b_usable";
        private bool _ready, _off;
        private readonly List<StonePile> _piles = new List<StonePile>();
        private float _watchUntil = -1f;
        private bool _reported;

        public override void OnMissionTick(float dt)
        {
            if (_off) return;
            try
            {
                if (!_ready)
                {
                    Setup();
                    return;
                }
                if (_watchUntil >= 0f && Mission.CurrentTime > _watchUntil) ReportPickUp();
            }
            catch (Exception ex)
            {
                _off = true;
                SotorLog.Warn($"Hideout stones failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Setup()
        {
            if (Agent.Main == null || !Agent.Main.IsActive()) return;
            _ready = true;
            if (!SotorHunterHideoutPatches.HunterFightNow || Mission.GetMissionBehavior<HideoutMissionController>() == null)
            {
                _off = true;
                return;
            }
            _piles.AddRange(Mission.MissionObjects.OfType<StonePile>());

            if (_piles.Count > 0) Mission.IsMainAgentObjectInteractionEnabled = true;
            int playerOnly = 0;
            foreach (StonePile p in _piles)
            {
                if (p.GameEntity.GetPrefabName() != PlayerOnlyPilePrefab) continue;
                p.SetIsDisabledForAI(true);
                playerOnly++;
            }
            SotorLog.Info($"Hideout stones: {_piles.Count} stone pile(s): {string.Join(", ", _piles.Select(p => p.GameEntity.GetPrefabName()))}; {playerOnly} left to you (no AI).");
        }

        public override void OnObjectUsed(Agent userAgent, UsableMissionObject usedObject)
        {
            base.OnObjectUsed(userAgent, usedObject);
            if (_off || userAgent == null || userAgent != Agent.Main || usedObject == null) return;
            if (!_piles.Any(p => p.StandingPoints != null && p.StandingPoints.Contains(usedObject as StandingPoint))) return;
            SotorLog.Info("Hideout stones: you use a stone pile's pick-up spot (native's pickup starts).");
            _watchUntil = Mission.CurrentTime + 2.5f;
            _reported = false;
        }

        private void ReportPickUp()
        {
            _watchUntil = -1f;
            if (_reported || Agent.Main == null) return;
            _reported = true;
            MissionWeapon extra = Agent.Main.Equipment[EquipmentIndex.ExtraWeaponSlot];
            string held = extra.IsEmpty ? "nothing" : extra.Item?.StringId ?? "?";
            SotorLog.Info($"Hideout stones: after native's pickup you hold {held} in the extra slot (action {Agent.Main.GetCurrentAction(1)}).");
        }
    }
}
