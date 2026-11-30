using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{
    internal static class AbilityMissionModeHelper
    {
        public static bool IsAbilityHudMissionMode(Mission mission)
        {
            if (mission == null)
            {
                return false;
            }

            if (SotorMythicHooks.SpellsOn(mission)) return true;

            var mode = (int)mission.Mode;
            return mode == 2 || mode == 4;
        }

        public static bool IsBattleAbilityContext(Mission mission)
        {
            if (mission == null)
            {
                return false;
            }

            if (SotorMythicHooks.BansMagic(mission))
            {
                return false;
            }

            if (IsAbilityHudMissionMode(mission))
            {
                return true;
            }

            return IsMagicAllowedInMission(mission);
        }

        private const int CombatTypeArena = 1;
        private const int CombatTypeNone = 2;

        public static bool IsArenaMission(Mission mission)
        {
            return mission != null && (int)mission.CombatType == CombatTypeArena;
        }

        private static Mission _arenaCacheMission;
        private static bool _arenaCacheResult;

        public static bool IsArenaOrTournamentMission(Mission mission)
        {
            if (mission == null) return false;
            if (ReferenceEquals(mission, _arenaCacheMission)) return _arenaCacheResult;

            bool found = false;
            try
            {
                foreach (var behavior in mission.MissionBehaviors)
                {
                    string name = behavior?.GetType().Name;

                    if (name == "TournamentFightMissionController"
                        || name == "ArenaPracticeFightMissionController"
                        || name == "FourbFightClubController")
                    {
                        found = true;
                        break;
                    }
                }
            }
            catch
            {
                found = false;
            }

            _arenaCacheMission = mission;
            _arenaCacheResult = found;
            return found;
        }

        private static readonly string[] FourberieMissionControllers =
        {
            "FourbMissionController", "BanditryMissionController", "FourbSafeHouseController", "FourbFightClubController",
            "FourbPitCivilcontroller", "FStealthMissionLogic", "FStealthSubMissionLogic",
        };

        private static Mission _fourberieCacheMission;
        private static bool _fourberieCacheResult;

        public static bool IsFourberieMission(Mission mission)
        {
            if (mission == null) return false;
            if (ReferenceEquals(mission, _fourberieCacheMission)) return _fourberieCacheResult;
            bool found = false;
            try
            {
                foreach (var behavior in mission.MissionBehaviors)
                {
                    string name = behavior?.GetType().Name;
                    if (name != null && System.Array.IndexOf(FourberieMissionControllers, name) >= 0)
                    {
                        found = true;
                        break;
                    }
                }
            }
            catch
            {
                found = false;
            }
            _fourberieCacheMission = mission;
            _fourberieCacheResult = found;
            return found;
        }

        public static bool IsMagicAllowedInMission(Mission mission)
        {
            if (mission == null) return false;

            if (SotorMythicHooks.BansMagic(mission)) return false;

            if (SotorMythicHooks.SpellsOn(mission)) return true;

            if ((int)mission.CombatType == CombatTypeNone) return false;

            if (!mission.IsFriendlyMission) return true;

            if (!IsAbilityHudMissionMode(mission)) return false;

            if (IsArenaOrTournamentMission(mission)) return true;

            return true;
        }
    }
}
