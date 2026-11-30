using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorSanctumNoLeave : MissionLogic
    {
        private float _saidAt = -10f;

        public override TaleWorlds.Library.InquiryData OnEndMissionRequest(out bool canLeave)
        {
            canLeave = Agent.Main == null || !Agent.Main.IsActive() || !SotorServantTrialCourt.LeavingBarred;
            if (!canLeave && Mission.CurrentTime - _saidAt > 3f)
            {
                _saidAt = Mission.CurrentTime;
                MBInformationManager.AddQuickInformation(GameTexts.FindText("str_can_not_retreat"));
            }
            return null;
        }
    }
}
