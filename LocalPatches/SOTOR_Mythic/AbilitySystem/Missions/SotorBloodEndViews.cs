using System;
using System.Collections.Generic;
using SandBox.View;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    internal static class SotorBloodEndViewParts
    {
        internal static List<MissionView> Base(Mission mission) => new List<MissionView>
        {
            new SandBox.View.Missions.MissionCampaignView(),
            new SandBox.View.Missions.MissionConversationCameraView(),
            SandBoxViewCreator.CreateMissionConversationView(mission),
            new SandBox.View.Missions.MissionSingleplayerViewHandler(),
            ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
            ViewCreator.CreateOptionsUIHandler(),
            ViewCreator.CreateMissionAgentStatusUIHandler(mission),
            ViewCreator.CreateSingleplayerMissionKillNotificationUIHandler(),
            ViewCreator.CreateMissionMainAgentEquipmentController(mission),
            ViewCreator.CreateMissionMainAgentEquipDropView(mission),
            ViewCreator.CreateMissionAgentLockVisualizerView(mission),
            ViewCreator.CreateMissionLeaveView(),
        };
    }

    public sealed class SotorSpottedCounterView : MissionView
    {
        private TaleWorlds.Engine.GauntletUI.GauntletLayer _layer;
        private SandBox.ViewModelCollection.Missions.NameMarker.Targets.Hideout.MissionStealthFailCounterVM _vm;
        private SotorStealthRules _rules;

        public override void OnMissionScreenInitialize()
        {
            base.OnMissionScreenInitialize();
            _vm = new SandBox.ViewModelCollection.Missions.NameMarker.Targets.Hideout.MissionStealthFailCounterVM();
            try
            {
                System.Reflection.FieldInfo line = typeof(SandBox.ViewModelCollection.Missions.NameMarker.Targets.Hideout.MissionStealthFailCounterVM)
                    .GetField("_countDownTextObject", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (line != null) line.SetValue(_vm, SotorText.GetObject("sotor_vp2_st_countdown").CopyTextObject());
                else SotorLog.Warn("Spotted counter: native's counter has no _countDownTextObject; its own line stays.");
            }
            catch (Exception ex) { SotorLog.Warn($"Spotted counter: its line could not be set ({ex.GetType().Name}): {ex.Message}"); }
            _layer = new TaleWorlds.Engine.GauntletUI.GauntletLayer("MissionStealthFailCounter", 10, false);
            _layer.LoadMovie("MissionStealthFailCounter", _vm);
            MissionScreen.AddLayer(_layer);
        }

        public override void AfterStart()
        {
            base.AfterStart();
            _rules = Mission.GetMissionBehavior<SotorStealthRules>();
        }

        public override void OnMissionScreenTick(float dt)
        {
            base.OnMissionScreenTick(dt);
            if (_rules == null || _vm == null) return;
            float elapsed = _rules.SpottedElapsed;
            _vm.UpdateFailCounter(elapsed, SotorStealthRules.SpottedFor, elapsed >= 0f);
        }

        public override void OnMissionScreenFinalize()
        {
            base.OnMissionScreenFinalize();
            _vm?.OnFinalize();
            if (_layer != null) MissionScreen.RemoveLayer(_layer);
            _layer = null;
        }
    }

    [ViewCreatorModule]
    public class SotorBloodEndViewCreator
    {

        [ViewMethod(SotorTownMassacre.MissionName)]
        public static MissionView[] OpenMassacre(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);

            list.Add(ViewCreator.CreateMissionObjectiveView(null));
            list.Add(new TaleWorlds.MountAndBlade.View.MissionViews.Sound.MusicSilencedMissionView());
            return list.ToArray();
        }

        [ViewMethod(SotorCountessNight.MissionName)]
        public static MissionView[] OpenNight(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(new TaleWorlds.MountAndBlade.View.MissionViews.Sound.MusicSilencedMissionView());
            return list.ToArray();
        }

        [ViewMethod(SotorTownStealth.MissionName)]
        public static MissionView[] OpenStealth(Mission mission)
        {

            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(SandBoxViewCreator.CreateMissionAgentAlarmStateView(mission));
            list.Add(new SotorSpottedCounterView());

            list.Add(SandBoxViewCreator.CreateMissionNameMarkerUIHandler(mission));
            return list.ToArray();
        }

        [ViewMethod(SotorRedWedding.MissionName)]
        public static MissionView[] OpenWedding(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(new TaleWorlds.MountAndBlade.View.MissionViews.Sound.MusicSilencedMissionView());
            return list.ToArray();
        }

        [ViewMethod(SotorCountessReturns.MissionName)]
        public static MissionView[] OpenReturns(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(new SotorBattleMusicView(true));
            return list.ToArray();
        }

        [ViewMethod(SotorKeepRoad.MissionName)]
        public static MissionView[] OpenRoad(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(new SotorBattleMusicView(true));

            list.Add(SandBoxViewCreator.CreateMissionNameMarkerUIHandler(mission));
            return list.ToArray();
        }

        [ViewMethod(SotorPrisonBreak.MissionName)]
        public static MissionView[] OpenPrisonBreak(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(SandBoxViewCreator.CreateMissionAgentAlarmStateView(mission));
            list.Add(new SotorSpottedCounterView());
            return list.ToArray();
        }
    }

    public static class SotorBloodEndFlow
    {
        private static Action _pending;
        private static string _what;
        private static int _tries;

        internal static bool Pending => _pending != null;

        internal static void OpenAfterThisMission(Action open, string what)
        {
            _pending = open;
            _what = what;
            _tries = 0;
            SotorNextFrame.Run(TryOpen);
        }

        private static void TryOpen()
        {
            Action open = _pending;
            if (open == null) return;

            var talk = Campaign.Current?.ConversationManager;
            bool ready = Mission.Current == null && Game.Current?.GameStateManager?.ActiveState is TaleWorlds.CampaignSystem.GameState.MapState
                         && talk != null && !talk.IsConversationFlowActive && !talk.IsConversationInProgress;
            if (!ready)
            {

                bool mapBack = Mission.Current == null && Game.Current?.GameStateManager?.ActiveState is TaleWorlds.CampaignSystem.GameState.MapState;
                if (mapBack || ++_tries < 1800) SotorNextFrame.Run(TryOpen);
                else
                {
                    _pending = null;
                    SotorLog.Warn($"Path of Blood: {_what} never found the map to open from.");
                }
                return;
            }
            _pending = null;
            try
            {
                open();
                SotorLog.Info($"Path of Blood: {_what} opens.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: {_what} failed to open ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
