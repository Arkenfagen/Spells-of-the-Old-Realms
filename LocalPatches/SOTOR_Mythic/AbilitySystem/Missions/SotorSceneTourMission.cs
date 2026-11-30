using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Missions.MissionLogics;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorSceneTourMission : MissionLogic
    {
        public sealed class TourScene
        {
            public readonly string Id;
            public readonly string SpawnPrefab;
            public readonly Vec3 Spawn;

            public readonly Vec2 Facing;

            public TourScene(string id, string spawnPrefab, Vec3 spawn) : this(id, spawnPrefab, spawn, Vec2.Forward)
            {
            }

            public TourScene(string id, string spawnPrefab, Vec3 spawn, Vec2 facing)
            {
                Id = id;
                SpawnPrefab = spawnPrefab;
                Spawn = spawn;
                Facing = facing.LengthSquared > 0.01f ? facing.Normalized() : Vec2.Forward;
            }
        }

        public static readonly TourScene[] Scenes =
        {

            new TourScene("RuinSeaside", "sp_player", new Vec3(515.034f, 219.325f, 31.909f)),
            new TourScene("Ruins_of_Erandel", "sp_player", new Vec3(155.294f, 143.213f, 0.426f)),
            new TourScene("Scene_Levente", "sp_player", new Vec3(618.005f, 332.505f, 106.656f)),
            new TourScene("battanian_burial_mound", "sp_player", new Vec3(453.359f, 545.965f, 1.145f)),

            new TourScene("sotor_vampire_keep", "sp_player", new Vec3(55.053f, 51.611f, 0.010f)),

            new TourScene(SotorGravemootMarket.SceneId, "sp_player", new Vec3(725.846f, 597.125f, 14.733f)),

            new TourScene(SotorGravemootPreview.SceneId, "sp_player", new Vec3(385.909f, 469.083f, 7.563f)),

            new TourScene("sotor_vampire_town", "sp_player", new Vec3(725.846f, 597.125f, 14.733f), new Vec2(-MathF.Sin(-0.752f), MathF.Cos(-0.752f))),

            new TourScene("sotor_vampire_house", "sp_player", new Vec3(35.967f, 65.620f, 21.427f), new Vec2(-MathF.Sin(1.550f), MathF.Cos(1.550f))),

            new TourScene("sotor_vampire_tavern", "sp_player", new Vec3(-2.373f, -36.232f, 0.008f)),
        };

        private readonly TourScene _scene;

        private static readonly HashSet<string> InBattleGear = new HashSet<string> { "sotor_vampire_house" };

        public SotorSceneTourMission(TourScene scene)
        {
            _scene = scene;
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                Mission.SetMissionMode(MissionMode.StartUp, true);
                Mission.IsInventoryAccessible = false;
                Team team = Mission.Teams.Add(BattleSideEnum.Defender, Hero.MainHero.MapFaction.Color, Hero.MainHero.MapFaction.Color2);
                Mission.PlayerTeam = team;
                var build = new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(team)
                    .InitialPosition(_scene.Spawn + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(_scene.Facing)
                    .NoHorses(true)
                    .CivilianEquipment(!InBattleGear.Contains(_scene.Id))
                    .Controller(AgentControllerType.Player);
                Agent agent = Mission.SpawnAgent(build);
                agent.FadeIn();
                SotorLog.Info($"Scene tour: {_scene.Id} at {_scene.SpawnPrefab} ({_scene.Spawn.x:0.0}, {_scene.Spawn.y:0.0}, {_scene.Spawn.z:0.0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Scene tour: {_scene?.Id} failed to start: {ex.GetType().Name}: {ex.Message}");
            }
        }

        public string SpawnTroll()
        {
            var troll = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>("sotor_troll");
            if (troll == null) return "The sotor_troll troop did not load.";
            Agent main = Agent.Main;
            if (main == null || !main.IsActive()) return "No player agent.";
            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            Team enemy = Mission.Teams.Attacker ?? Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2F4B2Fu, 0xFF1A1A1Au, null, true, false, true);
            Vec2 forward = main.LookDirection.AsVec2.Normalized();
            Vec3 at = main.Position + new Vec3(forward.x * 8f, forward.y * 8f, 0f);
            at.z = Mission.Scene.GetGroundHeightAtPosition(at) + 0.3f;
            Formation formation = enemy.GetFormation(FormationClass.Infantry);
            formation.BeginSpawn(1, false);
            Agent agent = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(troll))
                .Team(enemy)
                .Formation(formation)
                .InitialPosition(at)
                .InitialDirection(-forward)
                .NoHorses(true)
                .Controller(AgentControllerType.AI));
            formation.EndSpawn();
            agent.SetWatchState(Agent.WatchState.Alarmed);
            formation.SetMovementOrder(MovementOrder.MovementOrderCharge);
            SotorLog.Info($"Scene tour: a troll at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}): race {troll.Race}, monster {agent.Monster?.StringId}, health {agent.Health:0}/{agent.HealthLimit:0}.");
            return "A troll! Monster " + agent.Monster?.StringId + ", health " + (int)agent.Health + ".";
        }

        private static readonly string[] HunterLineup =
        {
            "sotor_wh_zealot", "sotor_wh_templar", "sotor_wh_warrior_priest",
            "sotor_wh_retinue", "sotor_wh_retinue_hunter", "sotor_wh_retinue_headhunter",
            "sotor_wh_inquisitor", "sotor_wh_halder",
        };

        public string ShowHunters()
        {
            Agent main = Agent.Main;
            if (main == null || !main.IsActive()) return "No player agent.";
            Vec2 forward = main.LookDirection.AsVec2.Normalized();
            Vec2 side = new Vec2(-forward.y, forward.x);
            float spacing = 1.6f, ahead = 6f;
            int n = HunterLineup.Length, shown = 0;
            for (int i = 0; i < n; i++)
            {
                var troop = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(HunterLineup[i]);
                if (troop == null) continue;
                float offset = (i - (n - 1) / 2f) * spacing;
                Vec3 at = main.Position + new Vec3(forward.x * ahead + side.x * offset, forward.y * ahead + side.y * offset, 0f);
                at.z = Mission.Scene.GetGroundHeightAtPosition(at);
                Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(troop))
                    .Team(main.Team)
                    .InitialPosition(at)
                    .InitialDirection(-forward)
                    .NoHorses(true)
                    .Controller(AgentControllerType.None));
                shown++;
            }
            SotorLog.Info($"Scene tour: {shown} witch hunters lined up for a look.");
            return $"{shown} witch hunters in a row ahead of you (left to right: zealot, templar, warrior priest, retinue, hunter, headhunter, inquisitor, Halder).";
        }

        public static Mission Open(TourScene scene, params MissionBehavior[] extra)
        {
            return Open(scene, null, extra);
        }

        public static Mission Open(TourScene scene, Func<MissionInitializerRecord, MissionInitializerRecord> record, params MissionBehavior[] extra)
        {
            return Open(scene, "SotorSceneTour", record, extra);
        }

        public static Mission Open(TourScene scene, string missionName, Func<MissionInitializerRecord, MissionInitializerRecord> record, params MissionBehavior[] extra)
        {
            MissionInitializerRecord initializer = SandBoxMissions.CreateSandBoxMissionInitializerRecord(scene.Id, "", false, DecalAtlasGroup.All);
            if (record != null) initializer = record(initializer);
            return MissionState.OpenNew(
                missionName,
                initializer,
                mission => new MissionBehavior[]
                {
                    new MissionOptionsComponent(),
                    new CampaignMissionComponent(),
                    new MissionBasicTeamLogic(),
                    new BasicLeaveMissionLogic(),
                    new MissionAgentLookHandler(),
                    new MissionFacialAnimationHandler(),
                    new HeroSkillHandler(),
                    new SotorSceneTourMission(scene),
                }.Concat(extra ?? new MissionBehavior[0]).ToArray(),
                true, true);
        }
    }

    public static class SotorSceneTourConsoleCommand
    {
        [CommandLineFunctionality.CommandLineArgumentFunction("walk_scene", "sotor")]
        public static string WalkScene(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            string ids = string.Join(", ", SotorSceneTourMission.Scenes.Select(s => s.Id));
            if (args == null || args.Count == 0) return "Usage: sotor.walk_scene <scene id>. Scenes: " + ids;
            var scene = SotorSceneTourMission.Scenes.FirstOrDefault(s => string.Equals(s.Id, args[0], StringComparison.OrdinalIgnoreCase));
            if (scene == null) return "No scene " + args[0] + ". Scenes: " + ids;

            if (scene.Id == SotorVampireHouse.SceneId)
            {
                SotorVampireHouse.Open();
                return "Walking " + scene.Id + " with its people, Tab to leave.";
            }

            if (scene.Id == SotorGravemootMarket.SceneId || scene.Id == SotorGravemootPreview.SceneId)
                SotorSceneTourMission.Open(scene, SotorGravemootMarket.NoWinter);
            else
                SotorSceneTourMission.Open(scene);
            return "Walking " + scene.Id + ", Tab to leave.";
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("spawn_troll", "sotor")]
        public static string SpawnTroll(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var tour = Mission.Current?.GetMissionBehavior<SotorSceneTourMission>();
            if (tour == null) return "Walk a scene first (sotor.walk_scene <id>), then spawn the troll there.";
            return tour.SpawnTroll();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("show_hunters", "sotor")]
        public static string ShowHunters(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var tour = Mission.Current?.GetMissionBehavior<SotorSceneTourMission>();
            if (tour == null) return "Walk a scene first (sotor.walk_scene <id>), then line them up there.";
            return tour.ShowHunters();
        }
    }

    [ViewCreatorModule]
    public class SotorSceneTourViewCreator
    {
        [ViewMethod("SotorSceneTour")]
        public static MissionView[] OpenSceneTour(Mission mission)
        {
            return new List<MissionView>
            {
                ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                ViewCreator.CreateOptionsUIHandler(),
                ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                ViewCreator.CreateMissionLeaveView(),
            }.ToArray();
        }
    }
}
