using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Missions.MissionLogics.Hideout;
using SandBox.Objects.Cinematics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorRowanChains : MissionLogic
    {
        private enum State { Waiting, Off, Chained, Breaking, Freed }

        private const string KneelAction = "act_cutscene_execution_prisoner_idle";
        private const string BreakAction = "act_cutscene_break_chains_short";
        private const float ShoutRange = 9f, BreakFor = 2.2f, BehindBoss = 3.5f;

        private State _state = State.Waiting;
        private Agent _rowan;
        private Hero _hero;
        private float _keepAt, _breakUntil;
        private bool _shouted, _asking;
        private readonly List<GameEntity> _props = new List<GameEntity>();

        public override void OnMissionTick(float dt)
        {
            try
            {
                switch (_state)
                {
                    case State.Waiting: TrySpawn(); break;
                    case State.Chained: TickChained(); break;
                    case State.Breaking: if (Mission.CurrentTime >= _breakUntil) Join(); break;
                }
            }
            catch (Exception ex)
            {
                _state = State.Off;
                SotorLog.Warn($"Rowan's chains failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TrySpawn()
        {
            if (Agent.Main == null || !Agent.Main.IsActive()) return;
            _state = State.Off;
            if (!SotorHunterHideoutPatches.HunterFightNow) return;
            if (Mission.GetMissionBehavior<HideoutMissionController>() == null) return;
            if (SotorHunterHideout.RowanFate != 0) return;
            _hero = SotorHunterHideout.RowanForHouse();
            if (_hero?.CharacterObject == null || !_hero.IsAlive)
            {
                SotorLog.Warn("Rowan's chains: no Rowan hero to chain up.");
                return;
            }
            if (!Spot(out Vec3 at, out Vec2 facing))
            {
                SotorLog.Warn("Rowan's chains: no boss area (hideout_boss_fight) or no navmesh near it; Rowan is not placed.");
                return;
            }

            Equipment kit = new Equipment(_hero.BattleEquipment);
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++) kit[i] = EquipmentElement.Invalid;
            Team side = Mission.PlayerTeam ?? Agent.Main.Team;
            _rowan = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(_hero.CharacterObject))
                .Team(side)
                .Equipment(kit)
                .InitialPosition(at)
                .InitialDirection(facing)
                .NoHorses(true)
                .Controller(AgentControllerType.None));
            if (_rowan == null)
            {
                SotorLog.Warn("Rowan's chains: his agent could not be made.");
                return;
            }
            SOTOR.AbilitySystem.SotorAgentSide.Remember(_rowan, _rowan.Team);
            _rowan.SetTeam(Team.Invalid, false);
            Kneel();
            Props(at, facing);
            _state = State.Chained;
            SotorLog.Info($"Rowan's chains: Rowan kneels in chains at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}), {_props.Count} props beside him.");
            LogProps();
        }

        private bool Spot(out Vec3 at, out Vec2 facing)
        {
            at = Vec3.Zero;
            facing = Vec2.Forward;
            GameEntity area = Mission.Scene.FindEntityWithTag("hideout_boss_fight");
            HideoutBossFightBehavior fight = area?.GetFirstScriptOfType<HideoutBossFightBehavior>();
            if (fight == null) return false;
            fight.GetBossFrames(out MatrixFrame bossInit, out MatrixFrame bossTarget, 0f);
            fight.GetPlayerFrames(out MatrixFrame playerInit, out MatrixFrame playerTarget, 0f);
            Vec2 away = bossInit.origin.AsVec2 - playerTarget.origin.AsVec2;
            away = away.LengthSquared > 0.01f ? away.Normalized() : bossInit.rotation.f.AsVec2.Normalized();
            Vec2 side = new Vec2(-away.y, away.x);
            float[] back = { BehindBoss, BehindBoss - 1.5f, BehindBoss + 1.5f, 2f };
            float[] across = { 0f, 2f, -2f, 3.5f, -3.5f };
            foreach (float b in back)
            {
                foreach (float s in across)
                {
                    Vec2 p = bossInit.origin.AsVec2 + away * b + side * s;
                    Vec3 probe = new Vec3(p.x, p.y, bossInit.origin.z);
                    PathFaceRecord face = PathFaceRecord.NullFaceRecord;
                    Mission.Scene.GetNavMeshFaceIndex(ref face, probe, true);
                    if (!face.IsValid()) continue;
                    at = new WorldPosition(Mission.Scene, UIntPtr.Zero, probe, false).GetGroundVec3();
                    if (Math.Abs(at.z - bossInit.origin.z) > 2.5f) at.z = bossInit.origin.z;
                    facing = -away;
                    return true;
                }
            }
            return false;
        }

        private void Kneel()
        {
            if (_rowan == null || !_rowan.IsActive()) return;
            ActionIndexCache kneel = ActionIndexCache.Create(KneelAction);
            if (_rowan.GetCurrentAction(0) == kneel) return;
            _rowan.SetActionChannel(0, kneel, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
        }

        private static readonly System.Reflection.FieldInfo HideoutPhase =
            HarmonyLib.AccessTools.Field(typeof(HideoutMissionController), "_hideoutMissionState");
        private const int CutSceneBeforeBossFight = 3;

        private bool BossFightBegun()
        {
            HideoutMissionController controller = Mission.GetMissionBehavior<HideoutMissionController>();
            if (controller == null || HideoutPhase == null) return false;
            return Convert.ToInt32(HideoutPhase.GetValue(controller)) >= CutSceneBeforeBossFight;
        }

        private void TickChained()
        {
            if (_rowan == null || !_rowan.IsActive())
            {
                _state = State.Off;
                return;
            }
            if (BossFightBegun())
            {
                _state = State.Off;
                _rowan.FadeOut(false, false);
                SotorLog.Info("Rowan's chains: the boss fight begins with Rowan still in chains; he is gone (the talk after the battle frees him).");
                return;
            }
            if (Mission.CurrentTime >= _keepAt)
            {
                _keepAt = Mission.CurrentTime + 0.5f;
                Kneel();
            }
            Agent main = Agent.Main;
            if (!_shouted && main != null && main.IsActive() && main.Position.Distance(_rowan.Position) <= ShoutRange)
            {
                _shouted = true;
                Shout("sotor_vp2_hh_rowan_chained");
            }
        }

        public override bool IsThereAgentAction(Agent userAgent, Agent otherAgent)
        {
            return _state == State.Chained && !_asking && otherAgent != null && otherAgent == _rowan && userAgent == Agent.Main;
        }

        public override void OnAgentInteraction(Agent userAgent, Agent agent, sbyte agentBoneIndex)
        {
            if (_state != State.Chained || _asking || agent != _rowan || userAgent != Agent.Main) return;
            _asking = true;
            try
            {
                string title = _hero?.Name?.ToString() ?? "";
                InformationManager.ShowInquiry(new InquiryData(title, SotorText.Rendered("sotor_vp2_hh_rowan_chained"), true, true,
                    SotorText.Rendered("sotor_vp2_hh_rowan_untie"), SotorText.Rendered("sotor_vp2_hh_rowan_leave"),
                    () => { _asking = false; Untie(); },
                    () => { _asking = false; SotorLog.Info("Rowan's chains: you left him in chains for now."); }), true);
            }
            catch (Exception ex)
            {
                _asking = false;
                SotorLog.Warn($"Rowan's chains: the choice could not open ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Untie()
        {
            if (_state != State.Chained || _rowan == null || !_rowan.IsActive()) return;
            _state = State.Breaking;
            _breakUntil = Mission.CurrentTime + BreakFor;
            ActionIndexCache breakFree = ActionIndexCache.Create(BreakAction);
            _rowan.SetActionChannel(0, breakFree, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            SotorLog.Info("Rowan's chains: you untie him.");
        }

        private void Join()
        {
            _state = State.Freed;
            if (_rowan == null || !_rowan.IsActive()) return;
            Team ours = Mission.PlayerTeam ?? Agent.Main?.Team;
            if (ours != null) _rowan.SetTeam(ours, false);
            Formation formation = ours?.FormationsIncludingEmpty.FirstOrDefault(f => f.CountOfUnits > 0)
                                  ?? ours?.GetFormation(FormationClass.Infantry);
            if (formation != null) _rowan.Formation = formation;

            int armed = 0;
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
            {
                EquipmentElement e = _hero.BattleEquipment[i];
                if (e.IsEmpty || e.Item == null) continue;
                MissionWeapon weapon = new MissionWeapon(e.Item, e.ItemModifier, null);
                _rowan.EquipWeaponWithNewEntity(i, ref weapon);
                armed++;
            }
            _rowan.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            _rowan.Controller = AgentControllerType.AI;
            _rowan.SetWatchState(Agent.WatchState.Alarmed);
            Shout("sotor_vp2_hh_rowan_freed");
            SotorLog.Info($"Rowan's chains: Rowan fights with you ({armed} weapon(s), formation {formation?.FormationIndex.ToString() ?? "none"}).");
        }

        private void Shout(string id)
        {
            try
            {
                TextObject line = SotorText.GetObject(id);
                CharacterObject who = _hero?.CharacterObject;
                MBInformationManager.AddQuickInformation(line, 2500, who, null, "");
                if (who != null) SotorVoiceActingCompat.Speak(null, who, line.ToString());
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rowan's chains: his line {id} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const uint JugTint = 0xFF3B3B3Bu;

        private void Props(Vec3 at, Vec2 facing)
        {
            Vec2 f = facing.Normalized();
            Vec2 s = new Vec2(-f.y, f.x);
            float yaw = (float)Math.Atan2(-f.x, f.y);

            Vec3 jug = Floor(at, at.AsVec2 + s * 0.9f + f * 0.25f);
            GameEntity jugEntity = Prop("empire_street_pottery_05_b", jug, yaw - 0.965f);
            if (jugEntity != null)
            {
                try
                {
                    jugEntity.SetFactorColor(JugTint);
                    foreach (GameEntity child in jugEntity.GetChildren()) child.SetFactorColor(JugTint);
                }
                catch { }
            }
            Decal("blood_terrain_decal_4", Floor(at, at.AsVec2 + s * 0.75f + f * 0.6f) + new Vec3(0f, 0f, 0.3f), yaw + 1.515f, new Vec3(1.865f, 0.875f, 2.421f), null);

            Vec2 pile = at.AsVec2 - s * 1.7f - f * 0.6f;
            Vec3 p0 = Floor(at, pile);
            Prop("bd_barrel_a", Floor(at, pile - s * 0.48f), yaw - 1.405f);
            Prop("bd_barrel_a", Floor(at, pile + s * 0.48f), yaw - 0.405f);
            Prop("bd_barrel_a", p0 + new Vec3(0f, 0f, 1.15f), yaw - 1.230f);
            Decal("blood_terrain_decal_9", p0 + new Vec3(0f, 0f, 0.3f), yaw, new Vec3(1.5f, 1.5f, 1.5f), null);
            Decal("blood_decal_a", p0 + new Vec3(0f, 0f, 0.6f), yaw, new Vec3(1.6f, 1.6f, 1.6f), new[] { 0.5f, 0.5f, 0f, 0.5f });
            Decal("blood_terrain_decal_1", Floor(at, (pile + at.AsVec2) * 0.5f) + new Vec3(0f, 0f, 0.3f), yaw - 2.885f, new Vec3(1.544f, 1.544f, 1.544f), null);
        }

        private void LogProps()
        {
            foreach (GameEntity e in _props)
            {
                try
                {
                    if (e == null) continue;
                    Vec3 p = e.GlobalPosition, lo = e.GlobalBoxMin, hi = e.GlobalBoxMax;
                    int meshes = e.GetComponentCount(GameEntity.ComponentType.MetaMesh), decals = e.GetComponentCount(GameEntity.ComponentType.Decal);
                    int kids = e.ChildCount;
                    SotorLog.Info($"Rowan's chains: prop '{e.Name}' at ({p.x:0.00}, {p.y:0.00}, {p.z:0.00}), {meshes} mesh(es), {decals} decal(s), " +
                                  $"{kids} child(ren), box {hi.x - lo.x:0.00} x {hi.y - lo.y:0.00} x {hi.z - lo.z:0.00}, visible {e.IsVisibleIncludeParents()}.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Rowan's chains: a prop could not be read ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private Vec3 Floor(Vec3 his, Vec2 p)
        {
            float z = Mission.Scene.GetGroundHeightAtPosition(new Vec3(p.x, p.y, his.z + 1.2f));
            if (z < his.z - 0.8f || z > his.z + 1.0f) z = his.z;
            return new Vec3(p.x, p.y, z);
        }

        private GameEntity Prop(string prefab, Vec3 at, float yaw)
        {
            try
            {
                MatrixFrame frame = MatrixFrame.Identity;
                frame.rotation.RotateAboutUp(yaw);
                frame.origin = at;
                GameEntity e = GameEntity.Instantiate(Mission.Scene, prefab, frame, true);
                if (e != null) _props.Add(e);
                return e;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rowan's chains: prop {prefab} failed ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private void Decal(string material, Vec3 at, float yaw, Vec3 scale, float[] argument)
        {
            try
            {
                Material m = Material.GetFromResource(material);
                if (m == null)
                {
                    SotorLog.Warn($"Rowan's chains: decal material {material} not found.");
                    return;
                }
                GameEntity e = GameEntity.CreateEmpty(Mission.Scene, false);
                Decal decal = TaleWorlds.Engine.Decal.CreateDecal(null);
                decal.SetMaterial(m);
                if (argument != null && argument.Length == 4) decal.SetVectorArgument(argument[0], argument[1], argument[2], argument[3]);
                e.AddComponent(decal);
                MatrixFrame frame = MatrixFrame.Identity;
                frame.rotation.RotateAboutUp(yaw);
                frame.rotation.ApplyScaleLocal(scale);
                frame.origin = at;
                e.SetGlobalFrame(frame);
                decal.CheckAndRegisterToDecalSet();
                _props.Add(e);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rowan's chains: decal {material} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
