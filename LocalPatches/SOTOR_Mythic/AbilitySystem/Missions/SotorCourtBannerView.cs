using System;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorCourtBannerView : MissionView
    {
        public const string ShoutSound = "event:/ui/mission/multiplayer/lastmanstanding", TitleSound = "event:/ui/mission/multiplayer/roundstart",
            HoldSound = "event:/ui/notification/alert";
        public const float TalkFov = 38f;
        public const float HoldSeconds = 1.4f, TitleSeconds = 3.0f;

        private static string _pending;
        private static float _pendingFor;
        private static int _serial;

        private GauntletLayer _layer;
        private SotorCourtBannerVM _vm;
        private float _left;
        private int _seen;

        public static void Show(string text, string sound = ShoutSound, float seconds = HoldSeconds)
        {
            if (string.IsNullOrEmpty(text)) return;
            _pending = text;
            _pendingFor = seconds;
            _serial++;
            try
            {
                if (!string.IsNullOrEmpty(sound)) SoundEvent.PlaySound2D(sound);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Court banner: the stinger {sound} failed ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Court banner: \"{text}\" for {seconds:0.0} s.");
        }

        public static bool Up => _upNow;
        private static bool _upNow;

        public override void OnMissionScreenInitialize()
        {
            base.OnMissionScreenInitialize();
            _pending = null;
            _upNow = false;
            _seen = _serial;
            try
            {
                _vm = new SotorCourtBannerVM();
                _layer = new GauntletLayer("GauntletLayer", 300, false);
                _layer.LoadMovie("SotorCourtBanner", _vm);
                MissionScreen.AddLayer(_layer);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Court banner: the layer could not be made ({ex.GetType().Name}): {ex.Message}");
                _layer = null;
                _vm = null;
            }
        }

        private static readonly System.Reflection.FieldInfo CamFov =
            HarmonyLib.AccessTools.Field(typeof(TaleWorlds.MountAndBlade.View.Screens.MissionScreen), "_cameraSpecialCurrentFOV");
        private bool _widened, _fovWarned;

        private static readonly Vec3 ShoulderOffset = new Vec3(-0.75f, -0.15f, 0f);
        private Vec3 _shoulder = Vec3.Zero;

        private static readonly bool CameraFixesOn = false;

        private void TickTalkZoom(float dt)
        {
            if (Mission == null || MissionScreen == null) return;
            try
            {
                var court = SotorServantTrialCourt.Current;
                bool talking = TaleWorlds.CampaignSystem.Campaign.Current?.ConversationManager?.IsConversationInProgress == true;
                float cur = CamFov != null ? (float)CamFov.GetValue(MissionScreen) : 65f;
                bool want = court != null && court.InSequence && (talking || _widened) && cur > 1f && cur < TalkFov;
                _widened = want;
                float m = want ? TalkFov / cur : 1f;
                if (Math.Abs(Mission.CustomCameraFovMultiplier - m) > 0.001f) Mission.SetCustomCameraFovMultiplier(m);
                Vec3 target = want ? ShoulderOffset : Vec3.Zero;
                Vec3 step = target - _shoulder;
                if (step.LengthSquared > 1e-6f)
                {
                    float k = Math.Min(1f, 4f * dt);
                    _shoulder = step.LengthSquared < 1e-4f ? target : _shoulder + step * k;
                    Mission.SetCustomCameraLocalOffset(_shoulder);
                }
            }
            catch (Exception ex)
            {
                if (_fovWarned) return;
                _fovWarned = true;
                SotorLog.Warn($"Court camera: the wider talk camera failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static Vec2 _faceDir;
        private static int _faceTicks;

        public static void FaceCamera(Vec2 dir)
        {
            if (dir.LengthSquared < 0.01f) return;
            _faceDir = dir.Normalized();
            _faceTicks = 2;
        }

        private void TickFaceCamera()
        {
            if (_faceTicks <= 0 || MissionScreen == null) return;
            _faceTicks--;
            try
            {
                MissionScreen.CameraBearing = new Vec3(_faceDir.x, _faceDir.y, 0f).RotationZ;
                if (_faceTicks == 0) SotorLog.Info($"Court banner: your camera turned to ({_faceDir.x:0.00}, {_faceDir.y:0.00}).");
            }
            catch (Exception ex)
            {
                _faceTicks = 0;
                SotorLog.Warn($"Court banner: your camera could not be turned ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionScreenTick(float dt)
        {
            base.OnMissionScreenTick(dt);
            TickFaceCamera();
            if (CameraFixesOn) TickTalkZoom(dt);
            if (_vm == null) return;
            if (_seen != _serial && _pending != null)
            {
                _seen = _serial;
                _vm.BannerText = _pending;
                _vm.IsShown = true;
                _left = _pendingFor;
                _upNow = true;
                return;
            }
            if (!_vm.IsShown) return;
            _left -= dt;
            if (_left > 0f) return;
            _vm.IsShown = false;
            _upNow = false;
        }

        public override void OnMissionScreenFinalize()
        {
            try { if (_widened || Math.Abs(Mission.CustomCameraFovMultiplier - 1f) > 0.001f) Mission.SetCustomCameraFovMultiplier(1f); } catch { }
            try { if (_shoulder.LengthSquared > 0f) Mission.SetCustomCameraLocalOffset(Vec3.Zero); } catch { }
            _shoulder = Vec3.Zero;
            _widened = false;
            try { if (_layer != null) MissionScreen.RemoveLayer(_layer); } catch { }
            _vm?.OnFinalize();
            _layer = null;
            _vm = null;
            _pending = null;
            _upNow = false;
            base.OnMissionScreenFinalize();
        }
    }

    public class SotorCourtBannerVM : ViewModel
    {
        private string _bannerText = "";
        private bool _isShown;

        [DataSourceProperty]
        public string BannerText
        {
            get => _bannerText;
            set { if (value != _bannerText) { _bannerText = value; OnPropertyChangedWithValue(value, "BannerText"); } }
        }

        [DataSourceProperty]
        public bool IsShown
        {
            get => _isShown;
            set { if (value != _isShown) { _isShown = value; OnPropertyChangedWithValue(value, "IsShown"); } }
        }
    }
}
