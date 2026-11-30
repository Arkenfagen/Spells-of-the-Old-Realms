using System;
using System.Collections.Generic;
using SandBox.ViewModelCollection.Missions.NameMarker;
using SandBox.ViewModelCollection.Missions.NameMarker.Targets;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorDoorMarkerProvider : MissionNameMarkerProvider
    {
        private static readonly List<(string Mission, string Id, Vec3 At, string Icon, TextObject Name)> _doors =
            new List<(string, string, Vec3, string, TextObject)>();
        private static bool _registered;

        internal static void Show(string mission, string id, Vec3 at, string icon, TextObject name)
        {
            Ensure();
            _doors.RemoveAll(d => d.Id == id);
            _doors.Add((mission, id, at, icon, name));
        }

        internal static void Clear(string mission) => _doors.RemoveAll(d => d.Mission == mission);

        internal static void Ensure()
        {
            if (_registered) return;
            _registered = true;
            try
            {
                MissionNameMarkerFactory.DefaultContext.AddProvider<SotorDoorMarkerProvider>();
                SotorLog.Info("Door markers: our doors join native's Alt markers.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Door markers: could not join native's Alt markers ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void CreateMarkers(List<MissionNameMarkerTargetBaseVM> markers)
        {
            try
            {
                string now = MissionState.Current?.MissionName;
                foreach (var d in _doors)
                {
                    if (d.Mission != now) continue;
                    markers.Add(new MissionGenericMarkerTargetVM(d.Id, "Passage", d.Icon, d.At, d.Name));
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Door markers: a marker could not be made ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
