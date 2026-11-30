using System;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorBeltTorch
    {
        internal const string StickPrefab = "sotor_belt_torch_stick";
        private const string AbdomenBone = "abdomen";
        private const float FlameUp = 0.362f, LightUp = 0.5f;
        private const float LightRadius = 6f, LightIntensity = 30f, FlickerMagnitude = 0.35f, FlickerInterval = 0.5f;
        private static readonly Vec3 LightColor = new Vec3(1f, 0.682f, 0.294f);
        private static readonly Vec3 HipOffset = new Vec3(-0.21f, -0.02f, -0.2f);
        private static readonly Vec3 Lean = new Vec3(-0.2f, -0.45f, 1f);

        private readonly Agent _agent;
        private readonly sbyte _bone;
        private readonly Vec3 _lightAt;
        private CompositeComponent _stick;
        private ParticleSystem _flame;
        private GameEntity _light;

        private SotorBeltTorch(Agent agent, sbyte bone, Vec3 lightAt)
        {
            _agent = agent;
            _bone = bone;
            _lightAt = lightAt;
        }

        internal static SotorBeltTorch On(Scene scene, Agent agent, out string why)
        {
            why = null;
            Skeleton skeleton = agent?.AgentVisuals?.GetSkeleton();
            if (scene == null || skeleton == null || !skeleton.IsValid)
            {
                why = "no skeleton";
                return null;
            }
            sbyte bone = 0;
            for (sbyte b = 0; b < skeleton.GetBoneCount(); b++)
                if (skeleton.GetBoneName(b) == AbdomenBone) { bone = b; break; }

            MatrixFrame boneFrame = skeleton.GetBoneEntitialFrame(bone);
            Vec3 up = Lean.NormalizedCopy();
            Vec3 ahead = new Vec3(0f, 1f, 0f);
            ahead = (ahead - up * Vec3.DotProduct(up, ahead)).NormalizedCopy();
            Vec3 side = Vec3.CrossProduct(ahead, up);
            MatrixFrame want = new MatrixFrame(new Mat3(side, ahead, up), boneFrame.origin + HipOffset);
            MatrixFrame stickAt = boneFrame.TransformToLocal(want);
            MatrixFrame flameAt = stickAt;
            flameAt.origin = stickAt.TransformToParent(new Vec3(0f, 0f, FlameUp));
            var torch = new SotorBeltTorch(agent, bone, stickAt.TransformToParent(new Vec3(0f, 0f, LightUp)));

            try
            {

                if (!GameEntity.PrefabExists(StickPrefab)) why = "no stick prefab";
                else
                {
                    torch._stick = agent.AddPrefabComponentToBone(StickPrefab, bone);
                    if (torch._stick != null) torch._stick.Frame = stickAt;
                }
            }
            catch (Exception ex)
            {
                why = $"no stick ({ex.GetType().Name})";
            }
            if (Items.SotorFireBallsFlameLogic.FlameOnBone(scene, agent, bone, flameAt, out _, out ParticleSystem flame, out bool noParticle))
                torch._flame = flame;
            else why = (why == null ? "" : why + ", ") + (noParticle ? "no flame particle" : "no flame");

            Light light = Light.CreatePointLight(LightRadius);
            if (light != null && light.IsValid)
            {
                light.Intensity = LightIntensity;
                light.LightColor = LightColor;
                light.SetShadowType(Light.ShadowType.NoShadow);
                light.SetLightFlicker(FlickerMagnitude, FlickerInterval);
                light.SetVisibility(true);
                torch._light = GameEntity.CreateEmpty(scene, false, false, false);
                torch._light.AddLight(light);
                torch.Follow();
            }
            else why = (why == null ? "" : why + ", ") + "no light";

            if (why == null) why = $"lit (abdomen bone {bone} at {boneFrame.origin.z:0.00} m)";
            return torch;
        }

        internal void Follow()
        {
            if (_light == null || _agent == null || !_agent.IsActive()) return;
            MBAgentVisuals visuals = _agent.AgentVisuals;
            Skeleton skeleton = visuals?.GetSkeleton();
            if (skeleton == null || !skeleton.IsValid) return;
            Vec3 at = visuals.GetGlobalFrame().TransformToParent(skeleton.GetBoneEntitialFrame(_bone).TransformToParent(_lightAt));
            MatrixFrame frame = new MatrixFrame(Mat3.Identity, at);
            _light.SetGlobalFrame(frame);
        }

        internal void PutOut()
        {
            try
            {
                if (_agent?.AgentVisuals != null && _agent.AgentVisuals.IsValid())
                {
                    _stick?.SetVisible(false);
                    _flame?.SetEnable(false);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Belt torch: putting out {_agent?.Name}'s failed ({ex.GetType().Name}): {ex.Message}");
            }
            _stick = null;
            _flame = null;
            if (_light == null) return;
            GameEntity light = _light;
            _light = null;
            try { light.Remove(0); }
            catch (Exception ex) { SotorLog.Warn($"Belt torch: its light would not go ({ex.GetType().Name}): {ex.Message}"); }
        }
    }
}
