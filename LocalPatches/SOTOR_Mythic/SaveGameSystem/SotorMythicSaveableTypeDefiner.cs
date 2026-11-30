using SOTOR.CampaignBehaviors;
using TaleWorlds.SaveSystem;

namespace SOTOR.SaveGameSystem
{

    public class SotorMythicSaveableTypeDefiner : SaveableTypeDefiner
    {
        public SotorMythicSaveableTypeDefiner()
            : base(881500)
        {
        }

        protected override void DefineClassTypes()
        {

            AddClassDefinition(typeof(SotorRaisedLogEntry), 7);

            AddClassDefinition(typeof(SOTOR.Quests.SotorMythicQuest), 8);

            AddClassDefinition(typeof(SOTOR.Quests.SotorGravemootQuest), 9);
        }
    }
}
