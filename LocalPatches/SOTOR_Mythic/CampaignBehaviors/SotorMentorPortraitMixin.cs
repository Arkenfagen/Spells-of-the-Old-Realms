using Bannerlord.UIExtenderEx.Attributes;
using Bannerlord.UIExtenderEx.ViewModels;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ViewModelCollection.Encyclopedia.Pages;

namespace SOTOR.CampaignBehaviors
{

    [ViewModelMixin("RefreshValues")]
    public class SotorMentorPortraitMixin : BaseViewModelMixin<EncyclopediaHeroPageVM>
    {
        public SotorMentorPortraitMixin(EncyclopediaHeroPageVM vm)
            : base(vm)
        {
            Paint();
        }

        public override void OnRefresh()
        {
            Paint();
        }

        private void Paint()
        {
            try
            {
                var vm = ViewModel;
                if (vm?.HeroCharacter == null || !(vm.Obj is Hero hero) || hero.StringId != SotorMentorDialogs.VisitingLichId) return;
                vm.HeroCharacter.ArmorColor1 = AbilitySystem.Missions.SotorMythicBaseMission.VisitorRobeColor;
                vm.HeroCharacter.ArmorColor2 = AbilitySystem.Missions.SotorMythicBaseMission.VisitorTrimColor;
            }
            catch (System.Exception ex)
            {

                SotorLog.Warn($"Encyclopedia: the Visiting Lich's portrait colours failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
