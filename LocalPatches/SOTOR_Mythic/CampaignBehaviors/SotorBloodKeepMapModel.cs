using System;
using System.Collections.Generic;
using SandBox.View.Map;
using SandBox.View.Map.Managers;
using SandBox.View.Map.Visuals;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Engine;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    internal static class SotorBloodKeepMapModel
    {
        private const string PrefabId = "sotor_blood_keep_map";

        private const float Scale = 1.0f;
        private const string PiecesGroup = "sotor_bk_pieces";

        private const float TorGateYaw = -2.9684f;

        private const float PieceFootprint = 0.45f, PieceSink = 0.06f;

        private static MapScreen _screen;
        private static string _forId;
        private static GameEntity _model;
        private static GameEntity _hideout;
        private static readonly List<string> _removedMeshes = new List<string>();
        private static readonly List<UIntPtr> _registered = new List<UIntPtr>();

        internal static void Tick(Settlement keep)
        {
            try
            {
                Ensure(keep);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep map model: failed ({ex.GetType().Name}): {ex.Message}; the hideout keeps its own look.");
                _forId = keep?.StringId;
            }
        }

        private static void Ensure(Settlement keep)
        {
            MapScreen screen = MapScreen.Instance;
            if (screen == null) return;
            if (screen != _screen)
            {

                _screen = screen; _model = null; _hideout = null; _forId = null;
                _removedMeshes.Clear(); _registered.Clear();
            }
            string want = keep?.StringId;
            if (_forId == want) return;
            if (_model != null) Detach();
            if (keep == null) { _forId = null; return; }

            SettlementVisualManager mgr = SettlementVisualManager.Current;
            if (mgr == null || !(Campaign.Current?.MapSceneWrapper is SandBox.MapScene ms)) return;
            _forId = want;
            SettlementVisual vis = mgr.GetVisualOfEntity(keep.Party) as SettlementVisual;
            GameEntity hideout = vis?.StrategicEntity ?? ms.Scene.GetCampaignEntityWithName(keep.Party.Id);
            if (hideout == null)
            {
                SotorLog.Warn($"Blood Keep map model: no map entity for {keep.StringId}; it keeps its own look.");
                return;
            }
            GameEntity model = GameEntity.Instantiate(ms.Scene, PrefabId, true);
            if (model == null)
            {
                SotorLog.Warn($"Blood Keep map model: the prefab {PrefabId} did not load (packs or prefab missing); the hideout keeps its own look.");
                return;
            }

            for (int i = hideout.MultiMeshComponentCount - 1; i >= 0; i--)
            {
                MetaMesh mm = hideout.GetMetaMesh(i);
                if (mm == null) continue;
                _removedMeshes.Add(mm.GetName());
                hideout.RemoveMultiMesh(mm);
            }

            Vec2 at = keep.GetPosition2D;
            float z = ms.Scene.GetTerrainHeight(at);
            Vec2 gate = keep.GatePosition.ToVec2();
            float yaw = (gate - at).LengthSquared > 0.01f ? MathF.Atan2(gate.y - at.y, gate.x - at.x) - TorGateYaw : 0f;
            MatrixFrame f = MatrixFrame.Identity;
            f.rotation.RotateAboutUp(yaw);
            f.rotation.ApplyScaleLocal(Scale);
            f.origin = new Vec3(at.x, at.y, z);
            hideout.AddChild(model, false);
            model.SetGlobalFrame(f);
            int grounded = SetOnGround(ms.Scene, model);
            model.SetReadyToRender(true);
            model.SetEntityEnvMapVisibility(false);

            if (vis != null)
            {
                var all = new List<GameEntity> { model };
                model.GetChildrenRecursive(ref all);
                foreach (GameEntity e in all)
                {
                    if (MapScreen.VisualsOfEntities.ContainsKey(e.Pointer)) continue;
                    MapScreen.VisualsOfEntities.Add(e.Pointer, vis);
                    _registered.Add(e.Pointer);
                }
            }
            keep.Party.SetVisualAsDirty();
            _model = model; _hideout = hideout;
            SotorLog.Info($"Blood Keep map model: TOR's keep stands at {keep.StringId} ({at.x:0.0}, {at.y:0.0}), scale {Scale}, "
                          + $"turned {yaw * 57.2958f:0} deg to its gate, {grounded} piece(s) set on the ground; the rock pile's {_removedMeshes.Count} mesh(es) removed.");
        }

        private static int SetOnGround(Scene scene, GameEntity model)
        {
            GameEntity group = null;
            for (int i = 0; i < model.ChildCount && group == null; i++)
            {
                GameEntity child = model.GetChild(i);
                if (child != null && child.Name == PiecesGroup) group = child;
            }
            if (group == null) return 0;
            float reach = PieceFootprint * Scale;
            int n = 0;
            for (int i = 0; i < group.ChildCount; i++)
            {
                GameEntity piece = group.GetChild(i);
                if (piece == null) continue;
                MatrixFrame g = piece.GetGlobalFrame();
                Vec2 c = g.origin.AsVec2;
                float low = scene.GetTerrainHeight(c);
                low = Math.Min(low, scene.GetTerrainHeight(c + new Vec2(reach, reach)));
                low = Math.Min(low, scene.GetTerrainHeight(c + new Vec2(-reach, reach)));
                low = Math.Min(low, scene.GetTerrainHeight(c + new Vec2(reach, -reach)));
                low = Math.Min(low, scene.GetTerrainHeight(c + new Vec2(-reach, -reach)));
                g.origin.z = low - PieceSink * Scale;
                piece.SetGlobalFrame(g);
                n++;
            }
            return n;
        }

        private static void Detach()
        {
            foreach (UIntPtr p in _registered) MapScreen.VisualsOfEntities.Remove(p);
            _registered.Clear();
            _model?.Remove(111);
            if (_hideout != null)
                foreach (string n in _removedMeshes)
                {
                    MetaMesh mm = MetaMesh.GetCopy(n, false, true);
                    if (mm != null) _hideout.AddMultiMesh(mm);
                }
            _removedMeshes.Clear();
            _model = null; _hideout = null;
        }
    }
}
