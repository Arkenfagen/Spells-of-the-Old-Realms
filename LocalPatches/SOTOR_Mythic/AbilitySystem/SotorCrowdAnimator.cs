using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public class SotorCrowdAnimator : MissionLogic
    {
        public const string Tag = "sotor_crowd";
        public const string Animation = "anim_audience_agents";
        private const float CheckEvery = 0.25f;

        private readonly List<GameEntity> _crowd = new List<GameEntity>();
        private int _clip = -1;
        private float _sinceCheck;

        public override void AfterStart()
        {
            try
            {
                foreach (GameEntity entity in Mission.Scene.FindEntitiesWithTag(Tag))
                {
                    if (entity.Skeleton == null) continue;
                    if (_clip < 0)
                    {
                        _clip = MBAnimation.GetAnimationIndexWithName(Animation);
                        if (_clip < 0) { SotorLog.Warn($"Crowd: no animation {Animation}; the crowd stands still."); return; }
                    }
                    entity.Skeleton.SetAnimationAtChannel(_clip, 0, Speed(), -1f, MBRandom.RandomFloat);
                    _crowd.Add(entity);
                }
                if (_crowd.Count > 0) SotorLog.Info($"Crowd: {_crowd.Count} figure(s) play {Animation}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Crowd: animation failed ({ex.GetType().Name}): {ex.Message}");
                _crowd.Clear();
            }
        }

        public override void OnMissionTick(float dt)
        {
            if (_crowd.Count == 0) return;
            _sinceCheck += dt;
            if (_sinceCheck < CheckEvery) return;
            _sinceCheck = 0f;
            foreach (GameEntity entity in _crowd)
            {
                Skeleton skeleton = entity.Skeleton;
                if (skeleton != null && skeleton.GetAnimationParameterAtChannel(0) > 0.99f)
                    skeleton.SetAnimationAtChannel(_clip, 0, Speed());
            }
        }

        private static float Speed() => 0.75f + MBRandom.RandomFloat * 0.25f;
    }
}
