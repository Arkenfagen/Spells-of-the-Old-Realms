using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorArenaExitDoor : UsableMissionObject
    {
        private sealed class Doorway
        {
            public string Name;
            public Vec3 At;
            public Vec2 UseSide;
            public float Width, Height;
        }

        private static readonly Vec2 SandMiddle = new Vec2(386.6f, 436.3f);

        private const float StandOut = 1.5f, PanelWidth = 2.4f, PanelHeight = 3.0f;

        private static Doorway Cell(string name, float x, float y, float z) =>
            new Doorway { Name = name, At = new Vec3(x, y, z), UseSide = (SandMiddle - new Vec2(x, y)).Normalized(), Width = PanelWidth, Height = PanelHeight };

        private static readonly Doorway[] Doorways =
        {
            new Doorway { Name = "under the VIP box", At = new Vec3(386.67f, 468.22f, 0.06f), UseSide = new Vec2(0f, -1f), Width = PanelWidth, Height = PanelHeight },
            new Doorway { Name = "at the south tunnel's end", At = new Vec3(409.07f, 409.59f, 0.06f), UseSide = new Vec2(0f, 1f), Width = PanelWidth, Height = PanelHeight },
            new Doorway { Name = "in the west wall", At = new Vec3(327.99f, 436.27f, 0.06f), UseSide = new Vec2(1f, 0f), Width = PanelWidth, Height = PanelHeight },
            new Doorway { Name = "in the east wall", At = new Vec3(445.03f, 436.28f, 0.06f), UseSide = new Vec2(-1f, 0f), Width = PanelWidth, Height = PanelHeight },
            Cell("the north cell", 363.90f, 455.94f, 0.11f),
            Cell("the northeast cell", 435.75f, 453.49f, 0.28f),
            Cell("the southeast cell", 434.38f, 418.22f, 0.10f),
        };

        internal static readonly Vec3 Spot = new Vec3(386.67f, 467.85f, 1.0f);
        private const string Prefab = "sotor_arena_exit_door";
        private const float Ahead = 0.03f, ChestHeight = 1.2f, UseReach = 2.2f, UseHeight = 2.5f, ProbeOut = 2.5f, ProbeIn = 1.0f, FaceSlack = 0.8f;

        internal bool Open;
        internal Action OnLeave;

        private string _name = "";
        private Vec3 _face;
        private static readonly List<SotorArenaExitDoor> _placed = new List<SotorArenaExitDoor>();
        private static Mission _placedIn;

        public SotorArenaExitDoor() : base(true)
        {
        }

        private string _actionId = "sotor_gmr_door_leave";

        protected override void OnInit()
        {
            base.OnInit();
            SetAction(_actionId);
            DescriptionMessage = SotorText.GetObject("sotor_gmr_door");
        }

        private void SetAction(string actionId)
        {
            _actionId = actionId;
            TextObject action = SotorText.GetObject(actionId);
            action.SetTextVariable("KEY", HyperlinkTexts.GetKeyHyperlinkText(HotKeyManager.GetHotKeyId("CombatHotKeyCategory", 13), 1f));
            ActionMessage = action;
        }

        public override bool IsFocusable => Open && Near(Agent.Main);

        public override bool IsDisabledForAgent(Agent agent) => !Open || agent == null || !agent.IsMainAgent || !Near(agent);

        private bool Near(Agent agent) =>
            agent != null && agent.IsActive() && agent.Position.AsVec2.DistanceSquared(_face.AsVec2) <= UseReach * UseReach
            && Math.Abs(agent.Position.z - (_face.z - ChestHeight)) <= UseHeight;

#if BL13
        public override TextObject GetDescriptionText(GameEntity gameEntity = null) => DescriptionMessage;
#elif BL14
        public override TextObject GetDescriptionText(WeakGameEntity gameEntity) => DescriptionMessage;
#else

        public override TextObject GetDescriptionText(WeakGameEntity gameEntity, Agent requesterAgent) => DescriptionMessage;
#endif

        public override void OnUse(Agent userAgent, sbyte agentBoneIndex)
        {
            base.OnUse(userAgent, agentBoneIndex);
            if (userAgent != null && userAgent.IsMainAgent && Open)
            {
                Open = false;
                Action leave = OnLeave;
                OnLeave = null;
                SotorLog.Info($"Gravemoot: you used the door {_name}.");
                try { leave?.Invoke(); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot: the door's leave failed ({ex.GetType().Name}): {ex.Message}"); }
            }

            SotorNextFrame.Run(() =>
            {
                try
                {
                    if (userAgent != null && userAgent.IsActive() && ReferenceEquals(userAgent.CurrentlyUsedGameObject, this))
                        userAgent.StopUsingGameObject(true);
                }
                catch { }
            });
        }

        internal static List<SotorArenaExitDoor> Place(Mission mission)
        {
            if (mission == null) return new List<SotorArenaExitDoor>();
            if (_placedIn == mission && _placed.Count > 0) return _placed;
            _placed.Clear();
            _placedIn = mission;
            var made = new List<string>();
            foreach (Doorway way in Doorways)
            {
                try
                {
                    SotorArenaExitDoor door = PlaceOne(mission.Scene, way, out string how);
                    if (door == null) continue;
                    _placed.Add(door);
                    made.Add($"{way.Name} ({how})");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot: the door {way.Name} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"Gravemoot: {made.Count} of {Doorways.Length} doors out of the arena (native's passage barrier, {Prefab}; usable within {UseReach:0.0} m): {string.Join("; ", made)}.");
            return _placed;
        }

        private static SotorArenaExitDoor PlaceOne(Scene scene, Doorway way, out string how)
        {
            Vec2 use = way.UseSide.Normalized();
            Vec3 standAt = way.At + new Vec3(use.x, use.y, 0f) * StandOut;
            SotorArenaExitDoor door = PlaceFacing(scene, way.Name, standAt, new Vec2(-use.x, -use.y), way.Width, way.Height, null, out how);
            how += $", {way.Width:0.0} x {way.Height:0.0} m";
            return door;
        }

        private static SotorArenaExitDoor Make(Scene scene, string name, Vec3 face, Vec2 use, float floor, float width, float height)
        {
            Mat3 rotation = Mat3.Identity;
            rotation.RotateAboutUp(MathF.Atan2(use.x, -use.y));
            rotation.ApplyScaleLocal(new Vec3(width, 1f, height));
            Vec3 at = face + new Vec3(use.x, use.y, 0f) * Ahead;
            at.z = floor;

            TaleWorlds.Engine.GameEntity entity = TaleWorlds.Engine.GameEntity.Instantiate(scene, Prefab, new MatrixFrame(rotation, at));
            SotorArenaExitDoor door = entity?.GetFirstScriptOfType<SotorArenaExitDoor>();
            if (door == null)
            {
                SotorLog.Warn($"Exit door: {name} was not made ({(entity == null ? "no prefab " + Prefab : "its script did not attach")}).");
                return null;
            }
            door._name = name;
            door._face = new Vec3(face.x, face.y, floor + ChestHeight);
            return door;
        }

        private const float FindReach = 5f, FindFallback = 1.5f;

        internal static SotorArenaExitDoor PlaceFacing(Scene scene, string name, Vec3 standAt, Vec2 toward, float width, float height,
            string actionId, out string how, float pullOut = 0f)
        {
            how = "not made";
            if (scene == null) return null;
            Vec2 dir = toward.Normalized();
            float floor = scene.GetGroundHeightAtPosition(standAt);
            if (float.IsNaN(floor) || Math.Abs(floor - standAt.z) > 2f) floor = standAt.z;
            Vec3 from = new Vec3(standAt.x, standAt.y, floor + ChestHeight);
            Vec3 to = from + new Vec3(dir.x, dir.y, 0f) * FindReach;
            Vec3 face;
            if (scene.RayCastForClosestEntityOrTerrain(from, to, out float distance, 0.01f))
            {
                face = from + new Vec3(dir.x, dir.y, 0f) * Math.Max(0.15f, distance - pullOut);
                how = $"its face {distance:0.00} m from where you stand{(pullOut > 0f ? $", the panel {pullOut:0.00} m nearer" : "")}";
            }
            else
            {
                face = from + new Vec3(dir.x, dir.y, 0f) * Math.Max(0.15f, FindFallback - pullOut);
                how = $"nothing hit within {FindReach:0} m, {FindFallback:0.0} m ahead";
            }
            SotorArenaExitDoor door = Make(scene, name, face, new Vec2(-dir.x, -dir.y), floor, width, height);
            if (door != null && actionId != null) door.SetAction(actionId);
            return door;
        }
    }
}
