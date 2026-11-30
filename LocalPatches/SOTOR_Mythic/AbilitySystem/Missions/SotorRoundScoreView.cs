using System;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.GauntletUI.Mission.Singleplayer;
using TaleWorlds.MountAndBlade.Missions.BattleScore;
using TaleWorlds.MountAndBlade.ViewModelCollection;
using TaleWorlds.MountAndBlade.ViewModelCollection.Scoreboard;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorRoundScoreContext : BattleScoreContext
    {
        internal bool Showing;
        internal Banner Attacker, Defender;
        public override bool IsPowerComparisonRelevant => Showing;
        public override Banner GetAttackerBanner() => Attacker;
        public override Banner GetDefenderBanner() => Defender;
    }

    public class SotorRoundScoreVM : ScoreboardBaseVM
    {
        private readonly SotorRoundScoreContext _context;

        public SotorRoundScoreVM(SotorRoundScoreContext context) : base(context)
        {
            _context = context;
        }

        public override void Initialize(IMissionScreen missionScreen, Mission mission, Action releaseSimulationSources, Action<bool> onToggle)
        {
            base.Initialize(missionScreen, mission, releaseSimulationSources, onToggle);
            IsSimulation = false;
            SimulationResult = "NotSimulation";
            Attackers = Side(BattleSideEnum.Attacker, null);
            Defenders = Side(BattleSideEnum.Defender, null);
        }

        internal void BeginRound(Banner attacker, Banner defender, uint attackerColor, uint defenderColor)
        {
            _context.Attacker = attacker;
            _context.Defender = defender;
            Attackers = Side(BattleSideEnum.Attacker, attacker);
            Defenders = Side(BattleSideEnum.Defender, defender);
            PowerComparer = new PowerLevelComparer(1.0, 1.0);
            PowerComparer.SetColors(Color.FromUint(defenderColor).ToString(), Color.FromUint(attackerColor).ToString());
            _context.Showing = true;
        }

        internal void EndRound() => _context.Showing = false;

        internal void Count(BattleSideEnum side, BasicCharacterObject who, int remaining, int dead, int wounded, int routed)
        {
            if ((side != BattleSideEnum.Attacker && side != BattleSideEnum.Defender) || who == null || Attackers == null || Defenders == null) return;
            GetSide(side).UpdateScores(null, false, who, remaining, dead, wounded, routed, 0, 0);
            PowerComparer?.Update(Defenders.CurrentPower, Attackers.CurrentPower, Defenders.InitialPower, Attackers.InitialPower);
        }

        private static SPScoreboardSideVM Side(BattleSideEnum side, Banner banner) =>
            new SPScoreboardSideVM(GameTexts.FindText("str_battle_result_side", side == BattleSideEnum.Attacker ? "attacker" : "defender"),
                banner, false, side == BattleSideEnum.Attacker);

        protected override void OnTick(float dt)
        {
        }

        public override void ExecuteQuitAction()
        {
        }
    }

    public class SotorRoundScoreView : MissionGauntletBattleScore
    {
        public SotorRoundScoreView() : base(new SotorRoundScoreVM(new SotorRoundScoreContext()))
        {
        }

        internal SotorRoundScoreVM Score => DataSource as SotorRoundScoreVM;

        public override void OnMissionScreenInitialize()
        {
            bool friendly = Mission.IsFriendlyMission;
            base.OnMissionScreenInitialize();
            Mission.IsFriendlyMission = friendly;
        }

        public override void OnMissionScreenTick(float dt)
        {
            DataSource?.Tick(dt);
        }
    }
}
