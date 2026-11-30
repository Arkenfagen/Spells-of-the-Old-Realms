using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal static class SotorTalkStaging
    {
        private const float Ring = 2.3f, TogetherNear = 4f, GroupNear = 6f, Apart = 0.9f;
        private static readonly float[] Angles = { 0f, -0.7f, 0.7f, -1.35f, 1.35f, -1.9f, 1.9f };

        internal static void Gather(Mission mission, Agent player, Agent first, params Agent[] others)
        {
            if (mission?.Scene == null || player == null || !player.IsActive() || first == null || !first.IsActive()) return;
            try
            {
                var cast = new List<Agent> { first };
                foreach (Agent a in others ?? Array.Empty<Agent>())
                    if (a != null && a.IsActive() && a != player && !cast.Contains(a)) cast.Add(a);
                if (player.Position.Distance(first.Position) <= TogetherNear && cast.All(a => a.Position.Distance(player.Position) <= GroupNear)) return;

                Vec3 mid = Ground(mission, (player.Position + first.Position) * 0.5f) ?? Ground(mission, player.Position) ?? player.Position;
                Vec2 face = first.Position.AsVec2 - player.Position.AsVec2;
                face = face.LengthSquared > 0.01f ? face.Normalized() : player.LookDirection.AsVec2.Normalized();
                Put(player, mid, face);

                var taken = new List<Vec3> { mid };
                int placed = 0;
                foreach (Agent a in cast)
                {
                    Vec3? spot = null;
                    foreach (float r in new[] { Ring, Ring * 0.75f, Ring * 1.3f })
                    {
                        foreach (float t in Angles)
                        {
                            Vec2 d = face;
                            d.RotateCCW(t);
                            Vec3? p = Ground(mission, mid + new Vec3(d.x * r, d.y * r, 0f));
                            if (p == null || taken.Any(q => q.Distance(p.Value) < Apart)) continue;
                            spot = p;
                            break;
                        }
                        if (spot != null) break;
                    }
                    if (spot == null) continue;
                    taken.Add(spot.Value);
                    Vec2 look = mid.AsVec2 - spot.Value.AsVec2;
                    Put(a, spot.Value, look.LengthSquared > 0.01f ? look.Normalized() : -face);
                    placed++;
                }
                SotorLog.Info($"Talk staging: you and {placed} of {cast.Count} gathered midway ({mid.x:0.0}, {mid.y:0.0}) for the talk.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Talk staging: the gathering failed ({ex.GetType().Name}): {ex.Message}; they talk where they stand.");
            }
        }

        internal static void GatherAround(Mission mission, Agent player, Agent anchor, params Agent[] others)
        {
            if (mission?.Scene == null || player == null || !player.IsActive() || anchor == null || !anchor.IsActive()) return;
            try
            {
                Vec3 at = anchor.Position;
                Vec2 dir = player.Position.AsVec2 - at.AsVec2;
                dir = dir.LengthSquared > 0.01f ? dir.Normalized() : anchor.LookDirection.AsVec2.Normalized();
                var taken = new List<Vec3> { at };
                Vec3? mine = Ground(mission, at + new Vec3(dir.x * 1.8f, dir.y * 1.8f, 0f)) ?? Ground(mission, at + new Vec3(dir.x * 1.2f, dir.y * 1.2f, 0f));
                if (mine != null && player.Position.Distance(at) > TogetherNear)
                {
                    Put(player, mine.Value, -dir);
                    taken.Add(mine.Value);
                }
                int placed = 0;
                foreach (Agent a in others ?? Array.Empty<Agent>())
                {
                    if (a == null || !a.IsActive() || a == player || a == anchor || a.Position.Distance(at) <= GroupNear) continue;
                    foreach (float t in new[] { 1.1f, -1.1f, 1.8f, -1.8f, 2.4f, -2.4f })
                    {
                        Vec2 d = dir;
                        d.RotateCCW(t);
                        Vec3? p = Ground(mission, at + new Vec3(d.x * Ring, d.y * Ring, 0f));
                        if (p == null || taken.Any(q => q.Distance(p.Value) < Apart)) continue;
                        taken.Add(p.Value);
                        Vec2 look = at.AsVec2 - p.Value.AsVec2;
                        Put(a, p.Value, look.LengthSquared > 0.01f ? look.Normalized() : -d);
                        placed++;
                        break;
                    }
                }
                SotorLog.Info($"Talk staging: you and {placed} gathered around {anchor.Name} for the talk.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Talk staging: the gathering failed ({ex.GetType().Name}): {ex.Message}; they talk where they stand.");
            }
        }

        internal static void Put(Agent a, Vec3 at, Vec2 face)
        {
            try { if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(false); } catch { }
            try { a.DisableScriptedMovement(); } catch { }
            try { if (!a.IsMainAgent) a.Formation = null; } catch { }
            a.TeleportToPosition(at);
            a.LookDirection = new Vec3(face.x, face.y, 0f);
            a.SetMovementDirection(in face);
        }

        internal static Vec3? Ground(Mission mission, Vec3 p)
        {
            try
            {
                Vec3 g = new WorldPosition(mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 1f), false).GetGroundVec3();
                if (!g.IsValid || Math.Abs(g.z - p.z) > 3f) return null;
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                mission.Scene.GetNavMeshFaceIndex(ref r, g, true);
                return r.IsValid() ? g : (Vec3?)null;
            }
            catch
            {
                return null;
            }
        }
    }
}
