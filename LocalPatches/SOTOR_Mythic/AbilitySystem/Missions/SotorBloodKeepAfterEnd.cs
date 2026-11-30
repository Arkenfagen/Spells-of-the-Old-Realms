using System;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public partial class SotorBloodKeepMission
    {
        private static readonly Vec3 MoonCrack = new Vec3(37.0f, 67.0f, 24.0f);
        private bool _moonLook;
        private Vec3 _moonSpot;
        private Vec2 _moonWasFacing;
        private static ActionIndexCache _lookout;
        private static bool _lookoutMade;

        internal static void RowanLooksAtTheMoon()
        {
            var m = Current;
            if (m?._rowan == null || !m._rowan.IsActive()) return;
            m._moonLook = true;
            m._moonSpot = m._rowan.Position;
            Vec2 was = m._rowan.LookDirection.AsVec2;
            m._moonWasFacing = was.LengthSquared > 0.0001f ? was.Normalized() : Vec2.Forward;
            m.HoldMoonward();
            m.PlayLookout();
        }

        internal static void RowanLooksBack()
        {
            Current?.EndMoonLook();
        }

        private Vec2 MoonWay => Norm(MoonCrack.AsVec2 - (_rowan?.Position.AsVec2 ?? MoonCrack.AsVec2));

        internal static bool TalkGaze(Agent agent, out Vec3 way)
        {
            way = Vec3.Zero;
            var m = Current;
            if (m == null || !m._moonLook || agent == null || !ReferenceEquals(agent, m._rowan)) return false;
            Vec2 flat = m.MoonWay;
            way = new Vec3(flat.x, flat.y, 0.35f).NormalizedCopy();
            return true;
        }

        private void HoldMoonward()
        {
            if (_rowan == null || !_rowan.IsActive()) return;
            try
            {
                Agent.AIScriptedFrameFlags flags = _rowan.GetScriptedFlags();
                if ((flags & Agent.AIScriptedFrameFlags.InConversation) != 0) _rowan.SetScriptedFlags(flags & ~Agent.AIScriptedFrameFlags.InConversation);
                var spot = new WorldPosition(Mission.Scene, UIntPtr.Zero, _moonSpot, false);
                _rowan.SetScriptedPositionAndDirection(ref spot, MoonWay.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
            }
            catch { }
        }

        private void EndMoonLook()
        {
            if (!_moonLook) return;
            _moonLook = false;
            if (_rowan == null || !_rowan.IsActive()) return;
            WalkToFacing(_rowan, _moonSpot, _moonWasFacing);
            try { _rowan.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
            if (Talking) try { _rowan.SetAsConversationAgent(true); } catch { }
        }

        private void PlayLookout()
        {
            if (_rowan == null || !_rowan.IsActive()) return;
            try
            {
                if (!_lookoutMade) { _lookout = ActionIndexCache.Create("act_lookout"); _lookoutMade = true; }
                if (_rowan.GetCurrentAction(0) == _lookout) return;
                _rowan.SetActionChannel(0, _lookout, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch { }
        }

        private void TickMoon()
        {
            if (!_moonLook) return;
            if (!Talking) { EndMoonLook(); return; }
            HoldMoonward();
            PlayLookout();
        }
    }
}
