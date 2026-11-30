using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox.Objects;
using SandBox.Objects.AnimationPoints;
using SandBox.Objects.Usables;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorServantBand
    {
        internal const string Pyre = "sotor_wedding_pyre", Feast = "sotor_wedding_feast";

        private static readonly AccessTools.FieldRef<MusicianGroup, SoundEvent> TrackRef = AccessTools.FieldRefAccess<MusicianGroup, SoundEvent>("_trackEvent");
        private static readonly AccessTools.FieldRef<MusicianGroup, BasicMissionTimer> GapRef = AccessTools.FieldRefAccess<MusicianGroup, BasicMissionTimer>("_gapTimer");
        private static readonly AccessTools.FieldRef<MusicianGroup, int> IndexRef = AccessTools.FieldRefAccess<MusicianGroup, int>("_currentTrackIndex");
        private static readonly AccessTools.FieldRef<SandBox.Conversation.MissionLogics.MissionConversationLogic, HashSet<Agent>> NoTalkRef =
            AccessTools.FieldRefAccess<SandBox.Conversation.MissionLogics.MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        private readonly string _where;
        private GameEntity _entity;
        private MusicianGroup _group;
        private readonly List<(Agent agent, PlayMusicPoint point)> _players = new List<(Agent, PlayMusicPoint)>();

        internal bool Has(Agent a) => a != null && _players.Any(p => p.agent == a);
        private SoundEvent _track;
        public float MinHeard = 20f, MaxHeard = 80f, Ear = 6f, Heard = 90f;
        public bool FollowEar;

        public bool StayPut;

        private void Silence()
        {
            try
            {
                SoundEvent track = TrackRef(_group);
                if (track != null)
                {
                    try { track.Stop(); track.Release(); } catch { }
                    TrackRef(_group) = null;
                }
                foreach (var (_, point) in _players)
                    try { if (point.HasUser) point.EndLoop(); } catch { }
                _group.SetPlayList(new List<SettlementMusicData>());
                GapRef(_group) = null;
                IndexRef(_group) = -1;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the band could not fall silent in place ({ex.GetType().Name}): {ex.Message}");
            }
            _track = null;
        }

        private SotorServantBand(string where)
        {
            _where = where;
        }

        internal Vec3 Position => _entity?.GlobalPosition ?? Vec3.Zero;

        internal static SettlementMusicData Song(string id) =>
            MBObjectManager.Instance.GetObjectTypeList<SettlementMusicData>().FirstOrDefault(t => t != null && t.StringId == id);

        internal const float NativeSpread = 1.65f;

        internal static SotorServantBand Start(Mission mission, Vec3 at, Vec2 face, string songId, string where, float spread = NativeSpread)
        {
            var band = new SotorServantBand(where);
            try
            {
                Mat3 rotation = Mat3.Identity;
                Vec2 f = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
                rotation.RotateAboutUp(MathF.Atan2(-f.x, f.y));
                band._entity = GameEntity.Instantiate(mission.Scene, "sp_npc_musicians_c", new MatrixFrame(rotation, at));
                band._group = band._entity?.GetFirstScriptOfType<MusicianGroup>();
                if (band._group == null)
                {
                    SotorLog.Warn($"{where}: the band could not be made (no MusicianGroup on sp_npc_musicians_c).");
                    return null;
                }
                if (Math.Abs(spread - NativeSpread) > 0.05f)
                {
                    Vec3 side = rotation.s;
                    foreach (PlayMusicPoint point in band._group.StandingPoints.OfType<PlayMusicPoint>())
                    {
                        try
                        {
                            var chair = point.GameEntity.Parent;
                            if (!chair.IsValid) continue;
                            MatrixFrame cf = chair.GetGlobalFrame();
                            float d = Vec3.DotProduct(cf.origin - at, side);
                            if (Math.Abs(d) < 0.1f) continue;
                            cf.origin += side * ((Math.Sign(d) * spread) - d);
                            chair.SetGlobalFrame(cf);
                        }
                        catch (Exception ex)
                        {
                            SotorLog.Warn($"{where}: a band chair could not be moved in ({ex.GetType().Name}): {ex.Message}");
                        }
                    }
                }
                Team team = mission.Teams.Add(BattleSideEnum.None, 0xFF6E1414u, 0xFF2A0A0Au);
                int which = 0;
                foreach (PlayMusicPoint point in band._group.StandingPoints.OfType<PlayMusicPoint>())
                {
                    if (which >= 2) break;
                    Agent a = SotorVampireHouse.SpawnServantMusician(mission, team, point.GameEntity.GetGlobalFrame(), which++, vampire: true);
                    if (a == null) continue;
                    a.SetMortalityState(Agent.MortalityState.Invulnerable);
                    try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                    try
                    {
                        var talk = mission.GetMissionBehavior<SandBox.Conversation.MissionLogics.MissionConversationLogic>();
                        if (talk != null) NoTalkRef(talk).Add(a);
                    }
                    catch { }
                    band._players.Add((a, point));
                }
                band.Play(songId);
                SotorLog.Info($"{where}: the band (the Elder's two, vampires) at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}), {band._players.Count} player(s), {songId ?? "silent"}.");
                return band;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{where}: the band failed ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        internal void Play(string songId)
        {
            if (_group == null || string.IsNullOrEmpty(songId)) return;
            SettlementMusicData song = Song(songId);
            if (song == null)
            {
                SotorLog.Warn($"{_where}: the song {songId} is not loaded; the band stays quiet.");
                return;
            }
            try
            {
                Hush();
                _group.SetPlayList(new List<SettlementMusicData> { song });
                GapRef(_group) = null;
                IndexRef(_group) = -1;
                foreach (var (agent, point) in _players)
                    if (agent != null && agent.IsActive() && !point.HasUser) try { agent.UseGameObject(point, -1); } catch { }
                SotorLog.Info($"{_where}: the band plays {songId}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the band could not switch to {songId} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal void PlayStandard()
        {
            if (_group == null) return;
            try
            {
                List<SettlementMusicData> songs = SotorVampireHouse.BandSongs();
                if (songs == null || songs.Count == 0) { SotorLog.Warn($"{_where}: no band songs loaded; the band stays quiet."); return; }
                Hush();
                _group.SetPlayList(songs);
                GapRef(_group) = null;
                IndexRef(_group) = -1;
                foreach (var (agent, point) in _players)
                    if (agent != null && agent.IsActive() && !point.HasUser) try { agent.UseGameObject(point, -1); } catch { }
                SotorLog.Info($"{_where}: the band plays its own music ({songs.Count} songs).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: the band's own music failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal void Leave()
        {
            Hush();
            foreach (var (agent, _) in _players)
                try { if (agent != null && agent.IsActive()) agent.FadeOut(true, false); } catch { }
            _players.Clear();
            _group = null;
            SotorLog.Info($"{_where}: the band leaves; the music stops.");
        }

        internal void Hush()
        {
            if (StayPut) { Silence(); return; }
            foreach (var (agent, point) in _players)
                try { if (agent != null && agent.IsActive() && agent.CurrentlyUsedGameObject != null) agent.StopUsingGameObject(false); } catch { }
            _track = null;
        }

        internal void Tick()
        {
            if (_group == null) return;
            try
            {
                SoundEvent track = TrackRef(_group);
                if (track == null) { _track = null; return; }
                if (!ReferenceEquals(track, _track))
                {
                    _track = track;
                    Vec3 was = track.GetEventMinMaxDistance();
                    track.SetEventMinMaxDistance(new Vec3(Math.Max(was.x, MinHeard), Math.Max(was.y, MaxHeard), was.z));
                }
                if (!FollowEar) return;
                Vec3 band = _entity.GlobalPosition, at = band;
                Agent main = Agent.Main;
                if (main != null && main.IsActive())
                {
                    Vec3 ear = main.GetEyeGlobalPosition();
                    Vec3 toBand = band - ear;
                    float far = toBand.Length;
                    if (far > Ear && far < Heard) at = ear + toBand * (Ear / far);
                }
                track.SetPosition(at);
            }
            catch
            {
                _group = null;
            }
        }
    }
}
