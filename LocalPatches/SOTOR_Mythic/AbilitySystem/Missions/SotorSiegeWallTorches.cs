using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal static class SotorSiegeWallTorches
    {
        internal const string Tag = "gravemoot_siege_torch";
        private const string Prefab = "torch_wall_a_cycleoff";
        private const float MiddleY = 436.25f;
        private static readonly float[] FromMiddle = { 3.6f, 6.8f, 12.6f };

        private const float ProbeFromX = 388f, ProbeToX = 368f, FaceMinX = 375.5f, FaceMaxX = 381f;
        private const float Height = 3.0f, Standoff = 0.03f, Side = 0.3f, GateStep = 0.5f;
        private const int GateTries = 4;

        internal static void Light(Mission mission)
        {
            Scene scene = mission?.Scene;
            if (scene == null || scene.FindEntityWithTag(Tag) != null) return;
            if (!GameEntity.PrefabExists(Prefab))
            {
                SotorLog.Warn($"Gravemoot siege: no {Prefab}; the palisade stays dark.");
                return;
            }
            int lit = 0;
            var notes = new List<string>();
            foreach (float d in FromMiddle)
                foreach (int side in new[] { -1, 1 })
                {
                    float y = MiddleY + side * d;
                    string why = null;
                    for (int t = 0; t <= GateTries; t++, y += side * GateStep)
                    {
                        why = Hang(scene, y);
                        if (why != "the gate") break;
                    }
                    if (why == null) lit++;
                    notes.Add(why == null ? $"{y:0.0}" : $"{y:0.0} ({why})");
                }
            SotorLog.Info($"Gravemoot siege: {lit} torch(es) on the palisade [{string.Join(", ", notes)}].");
        }

        private static string Hang(Scene scene, float y)
        {
            float ground = scene.GetGroundHeightAtPosition(new Vec3(ProbeFromX - 6f, y, 0f));
            float z = ground + Height;
            if (!Face(scene, y, z, out Vec3 at, out bool gate)) return "no wall";
            if (gate) return "the gate";
            Vec2 outward = new Vec2(1f, 0f);
            if (Face(scene, y - Side, z, out Vec3 a, out _) && Face(scene, y + Side, z, out Vec3 b, out _))
            {
                Vec2 along = (b - a).AsVec2;
                Vec2 n = new Vec2(along.y, -along.x);
                if (n.x < 0f) n = -n;
                if (n.Length > 0.01f) outward = n.Normalized();
            }

            Vec3 f = new Vec3(-outward.x, -outward.y, 0f), u = new Vec3(0f, 0f, 1f);
            Vec3 s = new Vec3(f.y, -f.x, 0f);
            MatrixFrame frame = new MatrixFrame(new Mat3(s, f, u), at + new Vec3(outward.x, outward.y, 0f) * Standoff);
            GameEntity torch = GameEntity.Instantiate(scene, Prefab, frame);
            if (torch == null) return "not made";
            torch.AddTag(Tag);
            return null;
        }

        private static bool Face(Scene scene, float y, float z, out Vec3 at, out bool gate)
        {
            at = Vec3.Zero;
            gate = false;
            Vec3 from = new Vec3(ProbeFromX, y, z), to = new Vec3(ProbeToX, y, z);
            if (!scene.RayCastForClosestEntityOrTerrain(from, to, out float distance, out WeakGameEntity hit, 0.01f)) return false;
            at = from + new Vec3(-1f, 0f, 0f) * distance;
            if (at.x < FaceMinX || at.x > FaceMaxX) return false;
            if (hit.IsValid)
            {
                WeakGameEntity root = hit.Root;
                string name = (root.IsValid ? root.Name : hit.Name) ?? "";
                gate = name.Contains("gate_outer") || (root.IsValid && root.HasScriptOfType<CastleGate>());
            }
            return true;
        }

        internal static void TakeDown(Mission mission)
        {
            Scene scene = mission?.Scene;
            if (scene == null) return;
            int gone = 0;
            foreach (GameEntity torch in scene.FindEntitiesWithTag(Tag).ToList())
            {
                try
                {
                    torch.Remove(0);
                    gone++;
                }
                catch (System.Exception ex)
                {
                    SotorLog.Warn($"Gravemoot siege: a palisade torch would not come down ({ex.GetType().Name}): {ex.Message}");
                }
            }
            if (gone > 0) SotorLog.Info($"Gravemoot siege: {gone} palisade torch(es) down with the castle.");
        }
    }
}
