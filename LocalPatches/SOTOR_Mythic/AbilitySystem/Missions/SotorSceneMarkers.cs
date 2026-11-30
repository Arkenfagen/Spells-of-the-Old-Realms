using System;
using System.Collections.Generic;
using TaleWorlds.Engine;
using TaleWorlds.Library;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorSceneMarkers
    {
        private readonly Scene _scene;
        private readonly string _who;
        private readonly List<string> _found = new List<string>();
        private readonly List<string> _coded = new List<string>();

        internal SotorSceneMarkers(Scene scene, string who)
        {
            _scene = scene;
            _who = who;
        }

        internal static Vec2 FaceOf(float yaw) => new Vec2(-(float)Math.Sin(yaw), (float)Math.Cos(yaw));

        internal static GameEntity Find(Scene scene, string name)
        {
            if (scene == null || string.IsNullOrEmpty(name)) return null;
            try { return scene.FindEntityWithTag(name) ?? scene.FindEntityWithName(name); }
            catch { return null; }
        }

        private static bool Read(GameEntity e, out Vec3 at, out Vec2 face)
        {
            at = Vec3.Zero;
            face = Vec2.Zero;
            if (e == null) return false;
            try
            {
                MatrixFrame f = e.GetGlobalFrame();
                at = f.origin;
                Vec2 fw = f.rotation.f.AsVec2;
                face = fw.LengthSquared > 0.01f ? fw.Normalized() : Vec2.Zero;
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal Vec3 Spot(string name, Vec3 coded, float codedYaw, out Vec2 face)
        {
            face = FaceOf(codedYaw);
            if (Read(Find(_scene, name), out Vec3 at, out Vec2 f))
            {
                if (f.LengthSquared > 0.01f) face = f;
                _found.Add(name);
                return at;
            }
            _coded.Add(name);
            return coded;
        }

        internal Vec3[] List(string prefix, int digits, Vec3[] coded, float[] codedYaws, out Vec2[] faces, out GameEntity[] entities)
        {
            var at = new List<Vec3>();
            var fs = new List<Vec2>();
            var es = new List<GameEntity>();
            string format = new string('0', Math.Max(1, digits));
            for (int i = 1; i < 1000; i++)
            {
                GameEntity e = Find(_scene, prefix + i.ToString(format));
                if (!Read(e, out Vec3 p, out Vec2 f)) break;
                int k = Math.Min(i - 1, coded.Length - 1);
                at.Add(p);
                fs.Add(f.LengthSquared > 0.01f ? f : FaceOf(codedYaws != null && k >= 0 && k < codedYaws.Length ? codedYaws[k] : 0f));
                es.Add(e);
            }
            if (at.Count >= coded.Length && at.Count > 0)
            {
                _found.Add($"{prefix}{1.ToString(format)}..{at.Count.ToString(format)}");
                faces = fs.ToArray();
                entities = es.ToArray();
                return at.ToArray();
            }
            _coded.Add(at.Count == 0 ? prefix + "*" : $"{prefix}* (only {at.Count} of {coded.Length} in order)");
            faces = new Vec2[coded.Length];
            for (int i = 0; i < coded.Length; i++) faces[i] = FaceOf(codedYaws != null && i < codedYaws.Length ? codedYaws[i] : 0f);
            entities = null;
            return (Vec3[])coded.Clone();
        }

        internal Vec3[] List(string prefix, int digits, Vec3[] coded, float[] codedYaws, out Vec2[] faces) =>
            List(prefix, digits, coded, codedYaws, out faces, out _);

        internal void Coded(string what) => _coded.Add(what);

        internal void Log()
        {
            SotorLog.Info($"{_who}: editor arrows: {_found.Count} read from the scene"
                          + (_found.Count > 0 ? $" ({string.Join(", ", _found)})" : "")
                          + (_coded.Count > 0 ? $"; the coded spots for {string.Join(", ", _coded)}" : "") + ".");
        }
    }
}
