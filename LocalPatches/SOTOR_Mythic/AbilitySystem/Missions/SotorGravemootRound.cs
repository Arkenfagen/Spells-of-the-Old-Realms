using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Missions.MissionLogics;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public abstract class SotorGravemootRound : MissionLogic
    {
        internal const string MissionName = "SotorGravemootRound";
        protected const string SceneId = SotorGravemootPreview.SceneId;

        internal const string SiegeTag = "gravemoot_siege";

        protected static readonly Vec2 SandCenter = new Vec2(386.5f, 436.5f);
        protected const float SandMinX = 334f, SandMaxX = 439f, SandMinY = 420f, SandMaxY = 453f;

        protected const string ArenaMasterId = SotorGravemootPreview.MasterId;
        protected const string CountId = SotorGravemootPreview.CountId;

        internal static readonly string[] NebChampionIds = { "sotor_gravemoot_neb_shadrach", "sotor_gravemoot_neb_meshach", "sotor_gravemoot_neb_abednego" };
        private const string VashChampionId = "sotor_vashti_champion";
        private const string WraithChampionId = "sotor_hell_wraith";

        private const int TripletSeed = 3303;

        private static readonly (string Id, int Weight)[] Entrants =
        {
            ("sotor_vampire_spawn", 3), ("sotor_vampire_bloodsworn", 2), ("sotor_vc_von_carstein_knight", 1),
            ("sotor_skeleton_warrior", 3), ("sotor_skeleton_champion", 2), ("sotor_grave_guard_warrior", 2),
            ("sotor_crypt_warrior", 2), ("sotor_crypt_wraith", 1), ("sotor_cairn_wraith", 1),
        };

        private static readonly uint[] TeamColors =
        {
            0xFF2B4C7Eu, 0xFF7A1E1Eu, 0xFF2F6B2Fu, 0xFF6A3D9Au, 0xFFB5651Du, 0xFF1F7A7Au, 0xFF8A8A2Au, 0xFF5A5A5Au,
        };

        private const float LeaveDelay = 8f;
        protected const int RibbonMs = 4000;

        private const float ReadyTime = 8f;
        private const string GoHorn = "event:/alerts/horns/attack";
        private readonly List<Agent> _held = new List<Agent>();
        private float _readyIn = -1f;

        public enum Group { Player, NebThree, VashChampion, WraithChampion, Other }

        protected readonly Dictionary<Agent, Group> Contestants = new Dictionary<Agent, Group>();
        protected bool Over;
        private bool _started, _askedOut;
        private float _leaveIn = -1f;

        internal SotorGravemootTournament Host;
        private bool _armed;
        internal bool IsActive => Host == null || _armed;

        internal Group? Winner { get; private set; }

        protected abstract string Name { get; }

        protected virtual bool AllowsMagic => false;

        protected virtual bool KeepsSiege => false;

        internal const string TrollGateTag = "gravemoot_troll_gate";
        protected virtual bool HasTrollGate => false;

        internal static void SetTrollGate(Mission mission, bool there)
        {
            GameEntity gate = mission?.Scene?.FindEntityWithTag(TrollGateTag);
            if (gate == null) return;
            if (gate.GetFirstScriptOfType<DestructableComponent>()?.IsDestroyed == true) return;
            CastleGate doors = gate.GetFirstScriptOfType<CastleGate>();
            if (there)
            {
                gate.SetVisibilityExcludeParents(true);
                gate.SetPhysicsState(true, true);
                doors?.CloseDoor();
            }
            else
            {
                doors?.OpenDoor();
                gate.SetVisibilityExcludeParents(false);
                gate.SetPhysicsState(false, true);
            }
            SotorLog.Info($"Gravemoot: the troll's gate {(there ? "there, shut" : "gone, the tunnel open")}{(doors == null ? " (no CastleGate script on it)" : "")}.");
        }

        private const float ExitX0 = 384.3f, ExitX1 = 388.9f, ExitInY = 457.0f, ExitMaxZ = 3f, WalkOutMost = 180f;
        private const string WalkOutLine = "sotor_gmr_walk_out";
        private bool _walkOut, _leftByDoor;
        private float _walkOutSince;

        private List<SotorArenaExitDoor> _doors = new List<SotorArenaExitDoor>();

        private static bool InTheDoor(Vec3 at) => at.x > ExitX0 && at.x < ExitX1 && at.y > ExitInY && at.z < ExitMaxZ;

        private void OpenTheDoor()
        {
            _leftByDoor = false;
            if (HasTrollGate) SetTrollGate(Mission, false);
            _doors = SotorArenaExitDoor.Place(Mission);
            foreach (SotorArenaExitDoor door in _doors)
            {
                door.Open = true;
                door.OnLeave = () => _leftByDoor = true;
            }
        }

        private void ShutTheDoor()
        {
            foreach (SotorArenaExitDoor door in _doors)
            {
                door.Open = false;
                door.OnLeave = null;
            }
        }

        private void MakePeace()
        {
            foreach (Team a in Mission.Teams)
                foreach (Team b in Mission.Teams)
                    if (a != b && a.IsEnemyOf(b)) a.SetIsEnemyOf(b, false);
        }

        internal static bool BansMagic(Mission mission)
        {
            if (mission == null) return false;
            var rounds = mission.MissionBehaviors.OfType<SotorGravemootRound>().ToList();
            if (rounds.Count == 0) return false;

            SotorGravemootRound active = rounds.FirstOrDefault(r => r.IsActive);
            return active == null || !active.AllowsMagic;
        }

        internal static SotorGravemootRound ActiveRound(Mission mission) =>
            mission?.MissionBehaviors.OfType<SotorGravemootRound>().FirstOrDefault(r => r.IsActive);
        protected virtual string KeepArenaSetTag => null;

        protected abstract void Setup();

        protected abstract void DecideOnSkip();
        protected virtual void Tick(float dt) { }

        protected virtual void OnGo() { }
        protected virtual void OnFallen(Agent fallen, Agent by, AgentState state) { }

        protected virtual void ClearSand() { }

        internal static readonly Dictionary<int, Func<SotorGravemootRound>> Rounds = new Dictionary<int, Func<SotorGravemootRound>>
        {
            [1] = () => new SotorGravemootSiege(),
            [2] = () => new SotorGravemootArchery(),
            [3] = () => new SotorGravemootJoust(),
            [4] = () => new SotorGravemootDuel(),
            [5] = () => new SotorGravemootFinal(),
        };

        internal static readonly Dictionary<string, int> RoundNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["siege"] = 1, ["melee"] = 1, ["archery"] = 2, ["joust"] = 3, ["duel"] = 4, ["magic"] = 4, ["final"] = 5, ["troll"] = 5,
        };

        public static Mission Open(SotorGravemootRound round)
        {

            MissionInitializerRecord record = SotorGravemootMarket.AtNightNoWinter(
                SandBoxMissions.CreateSandBoxMissionInitializerRecord(SceneId, "", false, DecalAtlasGroup.All));
            return MissionState.OpenNew(
                MissionName,
                record,
                mission => new MissionBehavior[]
                {
                    new MissionOptionsComponent(),
                    new CampaignMissionComponent(),
                    new MissionBasicTeamLogic(),
                    new BasicLeaveMissionLogic(),
                    new MissionAgentLookHandler(),
                    new MissionFacialAnimationHandler(),
                    new HeroSkillHandler(),
                    new AgentHumanAILogic(),
                    round,
                },
                true, true);
        }

        public override void AfterStart()
        {
            base.AfterStart();
            if (Host == null) Begin();
        }

        private void Begin()
        {
            Mission.SetMissionMode(MissionMode.Battle, true);
            Mission.IsFriendlyMission = false;
            Mission.IsInventoryAccessible = false;
            Mission.DoesMissionRequireCivilianEquipment = false;
            SotorGravemootPreview.Night(Mission, $"the {Name}");
            Try("the troll's gate", () => SetTrollGate(Mission, HasTrollGate));
            if (!KeepsSiege) Try("the siege's removal", RemoveSiege);
            Try("the tournament sets", () =>
            {
                GameEntity keep = KeepArenaSetTag != null ? Mission.Scene.FindEntityWithTag(KeepArenaSetTag) : null;
                SandBox.Tournaments.MissionLogics.TournamentBehavior.DeleteTournamentSetsExcept(keep);
            });
        }

        internal void Arm()
        {
            _armed = true;
            _started = false;
            _askedOut = false;
            _leaveIn = -1f;
            _readyIn = -1f;
            _fadedOut = false;
            _walkOut = false;
            _leftByDoor = false;
            ShutTheDoor();
            _held.Clear();
            Over = false;
            Winner = null;
            Contestants.Clear();
            Try("the arming", OnArmed);
            Begin();
            SotorLog.Info($"Gravemoot round ({Name}): armed by the tournament.");
        }

        protected virtual void OnArmed() { }

        private bool _fadedOut;
        protected virtual bool GoesBackUp => true;

        private void LeaveSoon()
        {
            if (_fadedOut || Host == null || !GoesBackUp || _leaveIn > SotorGravemootTournament.FadeTime) return;
            _fadedOut = true;
            Try("the fade back up", Host.ToBlack);
        }

        public override void OnMissionTick(float dt)
        {
            ShowNextLine();
            if (!IsActive) return;
            if (!_started)
            {
                _started = true;

                if (!KeepsSiege) Try("the siege's removal", RemoveSiege);
                var before = new HashSet<Agent>(Mission.Agents);
                Try("the setup", Setup);
                if (Host != null) Try("your wounds", () => Host.GiveYourWounds(Agent.Main, "on the sand"));
                Try("the wait for the horn", () => Hold(before));
                SotorLog.Info($"Gravemoot round ({Name}): {Contestants.Count} contestants on the sand; {_held.Count} held for {ReadyTime:0} s.");
                return;
            }
            KeepYouOnSand();
            if (_readyIn > 0f)
            {
                _readyIn -= dt;
                if (_readyIn <= 0f) Try("the horn", Go);
                return;
            }
            if (_walkOut)
            {
                Agent you = Agent.Main;
                bool gone = you == null || !you.IsActive();
                bool through = !gone && (_doors.Count > 0 ? _leftByDoor : InTheDoor(you.Position));
                bool late = Mission.CurrentTime - _walkOutSince > WalkOutMost;
                if (!gone && !through && !late) return;
                _walkOut = false;
                ShutTheDoor();
                _leaveIn = gone ? LeaveDelay : SotorGravemootTournament.FadeTime;
                SotorLog.Info($"Gravemoot round ({Name}): {(through ? "you walked out through the door" : gone ? "you fell on the way out" : $"not at the door after {WalkOutMost:0} s")}; leaving.");
                return;
            }
            if (_leaveIn > 0f)
            {
                _leaveIn -= dt;
                LeaveSoon();
                if (_leaveIn > 0f) return;
                if (Host == null)
                {
                    Mission.EndMission();
                    return;
                }

                if (_askedOut) Try("the knocked-out choice's close", InformationManager.HideInquiry);
                Try("the round's props", ClearSand);
                _armed = false;
                Host.RoundOver(this);
                return;
            }
            if (!Over) Try("the round", () => Tick(dt));
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            if (!IsActive || !_started || affectedAgent == null) return;
            if (!Over) Try("a fall", () => OnFallen(affectedAgent, affectorAgent, agentState));
            if (!Over) Try("a champion's fall", () => ChampionDown(affectedAgent));
            if (affectedAgent == Agent.Main && !Over && !_askedOut)
            {
                _askedOut = true;
                Try("the knocked-out choice", AskWatchOrSkip);
            }
        }

        private readonly HashSet<string> _downSaid = new HashSet<string>();
        private static readonly Dictionary<string, int> DownLines = new Dictionary<string, int>
        {
            { "vash", 5 }, { "neb_one", 5 }, { "neb_all", 4 },
        };
        private static readonly Dictionary<string, int> DownNext = new Dictionary<string, int>();

        protected virtual bool CallsNebbyFalls => true;

        private void ChampionDown(Agent fallen)
        {
            if (!Contestants.TryGetValue(fallen, out Group group)) return;

            string key = group == Group.VashChampion && fallen.Character?.StringId == VashChampionId ? "vash" : null;
            if (group == Group.NebThree && CallsNebbyFalls)
                key = Standing.Any(c => c.Key != fallen && c.Value == Group.NebThree) ? "neb_one" : "neb_all";
            if (key == null || !_downSaid.Add(key)) return;
            int n = DownNext.TryGetValue(key, out int i) ? i : MBRandom.RandomInt(DownLines[key]);
            DownNext[key] = (n + 1) % DownLines[key];
            Announce($"sotor_gmr_down_{key}_{n + 1}");
            SotorLog.Info($"Gravemoot round ({Name}): {fallen.Character?.StringId} down ({key}); the Arena Master calls it.");
        }

        private void Hold(HashSet<Agent> before)
        {
            _held.Clear();
            foreach (Agent a in Mission.Agents)
                if (a != null && a.IsActive() && !before.Contains(a) && a != Agent.Main) _held.Add(a);
            foreach (Agent a in _held) a.SetIsAIPaused(true);
            _readyIn = ReadyTime;
            if (ReadyLine != null) Announce(ReadyLine);
        }

        protected virtual string ReadyLine => "sotor_gmr_ready";

        private void Go()
        {
            foreach (Agent a in _held)
                if (a != null && a.IsActive()) a.SetIsAIPaused(false);
            _held.Clear();
            Try("the horn's sound", () => SoundEvent.PlaySound2D(GoHorn));
            Try("the round's start", OnGo);
            SotorLog.Info($"Gravemoot round ({Name}): the horn; the round begins.");
        }

        private void AskWatchOrSkip()
        {
            InformationManager.ShowInquiry(new InquiryData(

                SotorText.Rendered("sotor_gmr_out_title"), SotorText.Rendered("sotor_gmr_out_text"),
                true, true,
                SotorText.Rendered("sotor_gmr_out_watch"), SotorText.Rendered("sotor_gmr_out_skip"),
                null,
                () => { if (!Over && IsActive) Try("the skip", DecideOnSkip); }));
        }

        protected override void OnEndMission()
        {
            Over = true;
            if (_askedOut) Try("the knocked-out choice's close", InformationManager.HideInquiry);
            if (Host == null) Try("your Winds", RestoreYourWinds);
            base.OnEndMission();
        }

        private static void RestoreYourWinds()
        {
            Hero you = Hero.MainHero;
            if (you == null || you.GetExtendedInfo() == null) return;
            float was = you.GetWindsOfMagic();
            you.AddWindsOfMagic(you.GetMaxWindsOfMagic() - was);
            SotorLog.Info($"Gravemoot round (console): your Winds back, {was:0} -> {you.GetWindsOfMagic():0} / {you.GetMaxWindsOfMagic():0}.");
        }

        protected void Finish(string lineId, string why, string speakerId = ArenaMasterId)
        {
            if (Over) return;
            Over = true;
            Winner = lineId.EndsWith("_you", StringComparison.Ordinal) ? Group.Player
                : lineId.EndsWith("_neb", StringComparison.Ordinal) ? Group.NebThree
                : lineId.EndsWith("_vash", StringComparison.Ordinal) ? Group.VashChampion
                : Group.Other;
            SotorLog.Info($"Gravemoot round ({Name}): over, {why}; the winner's group {Winner}.");
            Announce(lineId, speakerId);
            foreach (Team team in Mission.Teams)
                foreach (Formation f in team.FormationsIncludingEmpty)
                    if (f.CountOfUnits > 0) f.SetMovementOrder(MovementOrder.MovementOrderStop);
            Agent you = Agent.Main;
            if (you == null || !you.IsActive())
            {
                _leaveIn = LeaveDelay;
                return;
            }
            _walkOut = true;
            _walkOutSince = Mission.CurrentTime;
            Try("the peace", MakePeace);
            Try("the door", OpenTheDoor);

            Announce(WalkOutLine);
            SotorLog.Info($"Gravemoot round ({Name}): you are still standing; the round waits for you at a door.");
        }

        private const float AnnounceGap = 3.5f;
        private static readonly Queue<(string LineId, string SpeakerId)> Lines = new Queue<(string, string)>();
        private static float _nextLineAt = -1f;
        private static Mission _linesMission;

        protected static void Announce(string lineId, string speakerId = ArenaMasterId)
        {
            Mission mission = Mission.Current;
            if (mission != _linesMission)
            {
                _linesMission = mission;
                Lines.Clear();
                _nextLineAt = -1f;
            }
            float now = mission?.CurrentTime ?? 0f;
            if (mission != null && (Lines.Count > 0 || now < _nextLineAt))
            {
                Lines.Enqueue((lineId, speakerId));
                return;
            }
            Show(lineId, speakerId);
            _nextLineAt = now + AnnounceGap;
        }

        private static void ShowNextLine()
        {
            Mission mission = Mission.Current;
            if (Lines.Count == 0 || mission == null || mission != _linesMission || mission.CurrentTime < _nextLineAt) return;
            var (lineId, speakerId) = Lines.Dequeue();
            Try("the announcer's line", () => Show(lineId, speakerId));
            _nextLineAt = mission.CurrentTime + AnnounceGap;
        }

        private static void Show(string lineId, string speakerId)
        {
            TextObject line = SotorText.GetObject(lineId);
            line.SetTextVariable("PLAYER_NAME", Hero.MainHero?.Name ?? new TextObject(""));

            if (Hero.MainHero != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", Hero.MainHero.CharacterObject, line);
            CharacterObject speaker = Get(speakerId);
            MBInformationManager.AddQuickInformation(line, RibbonMs, speaker, null, "");

            Try("the ribbon's voice", () => CampaignBehaviors.SotorVoiceActingCompat.Speak(null, speaker, line.ToString()));
        }

        private void RemoveSiege() => RemoveSiegeFrom(Mission);

        internal static void RemoveSiegeFrom(Mission mission)
        {
            if (mission?.Scene == null) return;
            int machines = 0, hidden = 0, pieces = 0;
            foreach (UsableMachine machine in mission.MissionObjects.OfType<UsableMachine>().Where(m => m.GameEntity.HasTag(SiegeTag)).ToList())
            {
                if (machine.IsDisabled) continue;
                Try("a machine's retirement", () => machine.Disable());
                machine.SetDisabledAndMakeInvisible(true, true);
                machines++;
            }

            foreach (GameEntity piece in mission.Scene.FindEntitiesWithTag(SiegeTag).ToList())
            {
                if (HasTaggedAncestor(piece)) continue;
                if (TakeOffTheSand(piece)) pieces++;
                else hidden++;
            }
            GameEntity named = mission.Scene.FindEntityWithName(SiegeTag);
            if (named != null && !named.HasTag(SiegeTag) && !HasTaggedAncestor(named))
            {
                if (TakeOffTheSand(named)) pieces++;
                else hidden++;
            }
            Try("the palisade's torches", () => SotorSiegeWallTorches.TakeDown(mission));

            Try("the castle's navmesh", () => SotorGravemootSiege.SetCastleFaces(false));
            SotorLog.Info($"Gravemoot round: the siege is gone ({machines} machine(s) off, {hidden} piece(s) hidden, {pieces} piece(s) removed).");
        }

        internal static bool TakeOffTheSand(GameEntity piece)
        {
            if (!HasScripts(piece))
            {
                piece.Remove(0);
                return true;
            }
            piece.SetVisibilityExcludeParents(false);
            piece.SetPhysicsState(false, true);
            return false;
        }

        private static bool HasScripts(GameEntity e)
        {
            if (e == null) return false;
            if (e.GetScriptComponents().Any()) return true;
            for (int i = 0; i < e.ChildCount; i++)
                if (HasScripts(e.GetChild(i))) return true;
            return false;
        }

        private static bool HasTaggedAncestor(GameEntity e)
        {
            for (GameEntity up = e?.Parent; up != null; up = up.Parent)
                if (up.HasTag(SiegeTag)) return true;
            return false;
        }

        protected static CharacterObject Get(string id) => MBObjectManager.Instance.GetObject<CharacterObject>(id);

        protected static List<(CharacterObject Who, Group Group)> Roster(int others)
        {
            var roster = new List<(CharacterObject, Group)> { (CharacterObject.PlayerCharacter, Group.Player) };

            Try("Vashti's champion", () => CampaignBehaviors.SotorMentorHeroes.Champion());
            CharacterObject vash = Get(VashChampionId), wraith = Get(WraithChampionId);
            foreach (string id in NebChampionIds)
            {
                CharacterObject neb = Get(id);
                if (neb != null) roster.Add((neb, Group.NebThree));
            }
            if (vash != null) roster.Add((vash, Group.VashChampion));
            if (wraith != null) roster.Add((wraith, Group.WraithChampion));
            for (int i = 0; i < others; i++)
            {
                CharacterObject who = Pick(Entrants);
                if (who != null) roster.Add((who, Group.Other));
            }
            return roster;
        }

        protected static CharacterObject Pick((string Id, int Weight)[] mix)
        {
            var loaded = mix.Select(m => (Who: Get(m.Id), m.Weight)).Where(m => m.Who != null).ToList();
            int total = loaded.Sum(m => m.Weight);
            if (total <= 0) return null;
            int roll = MBRandom.RandomInt(total);
            foreach (var m in loaded)
            {
                if (roll < m.Weight) return m.Who;
                roll -= m.Weight;
            }
            return loaded[0].Who;
        }

        protected static Equipment OwnArmor(CharacterObject who)
        {
            Equipment from = who == CharacterObject.PlayerCharacter ? Hero.MainHero?.BattleEquipment
                : who.BattleEquipments.Where(e => e != null).OrderBy(_ => MBRandom.RandomInt()).FirstOrDefault();
            return (from ?? new Equipment()).Clone(false);
        }

        protected static void ClearWeapons(Equipment eq)
        {
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                eq[slot] = EquipmentElement.Invalid;
        }

        protected static void ClearHorse(Equipment eq)
        {
            eq[EquipmentIndex.Horse] = EquipmentElement.Invalid;
            eq[EquipmentIndex.HorseHarness] = EquipmentElement.Invalid;
        }

        protected static ItemObject Item(string id) => MBObjectManager.Instance.GetObject<ItemObject>(id);

        protected static void Give(Equipment eq, EquipmentIndex slot, string itemId)
        {
            ItemObject item = Item(itemId);
            if (item != null) eq[slot] = new EquipmentElement(item);
            else SotorLog.Warn($"Gravemoot round: no item {itemId}.");
        }

        protected Team AddTeam(BattleSideEnum side, int colorIndex) =>
            AddTeam(side, TeamColors[colorIndex % TeamColors.Length], 0xFF1A1A1Au, null);

        protected Team AddTeam(BattleSideEnum side, uint color, uint color2, Banner banner) =>
            Host != null ? Host.PooledTeam(side, color, color2, banner) : Mission.Teams.Add(side, color, color2, banner, false, false, true);

        protected Agent Spawn(CharacterObject who, Group group, Team team, Formation formation, Vec3 at, Vec2 facing, Equipment eq, bool mounted,
            bool youInFormation = false)
        {
            bool you = who == CharacterObject.PlayerCharacter;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(at)
                .InitialDirection(facing.LengthSquared > 0.01f ? facing.Normalized() : Vec2.Forward)
                .NoHorses(!mounted)
                .Equipment(eq)
                .ClothingColor1(team.Color)
                .ClothingColor2(team.Color2)
                .Controller(you ? AgentControllerType.Player : AgentControllerType.AI);
            if (formation != null && (!you || youInFormation)) build.Formation(formation);

            if (group == Group.NebThree) SotorGravemootMarket.WithBody(build, who.GetBodyProperties(eq, TripletSeed));

            else if (group == Group.VashChampion && who.StringId == VashChampionId) SotorGravemootMarket.WithBody(build, SotorGravemootMarket.ChampionBody(who));
            Agent agent = Mission.SpawnAgent(build);
            agent.FadeIn();
            if (!you) agent.SetWatchState(Agent.WatchState.Alarmed);
            else
            {
                _yourStart = at;
                _hasYourStart = true;
            }
            Contestants[agent] = group;
            return agent;
        }

        private Vec3 _yourStart;
        private bool _hasYourStart, _toldChair;

        private void KeepYouOnSand()
        {
            Agent you = Agent.Main;
            if (!_hasYourStart || you == null || !you.IsActive()) return;
            UsableMissionObject used = you.CurrentlyUsedGameObject;
            if (used == null || !InAChair(used)) return;
            try { you.StopUsingGameObject(true); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot round ({Name}): you could not leave the chair ({ex.GetType().Name}): {ex.Message}"); }
            you.TeleportToPosition(_yourStart);
            if (_toldChair) return;
            _toldChair = true;
            SotorLog.Warn($"Gravemoot round ({Name}): you were in a chair ({used.GameEntity.Name}); back on the sand at ({_yourStart.x:0.0}, {_yourStart.y:0.0}).");
        }

        private static bool InAChair(UsableMissionObject used)
        {
            WeakGameEntity e = used.GameEntity;
            for (int i = 0; e.IsValid && i < 4; i++, e = e.Parent)
                if (e.GetFirstScriptOfType<SandBox.Objects.Usables.Chair>() != null) return true;
            return false;
        }

        protected Vec3 OnSand(Vec2 at)
        {
            Vec3 p = Ground(at);
            if (OnFace(p)) return p;
            for (float r = 0.5f; r <= NavSearch; r += 0.5f)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * (float)Math.PI / 8f;
                    Vec3 q = Ground(at + new Vec2((float)Math.Cos(a), (float)Math.Sin(a)) * r);
                    if (OnFace(q)) return q;
                }
            return p;
        }

        private const float NavSearch = 8f;

        private Vec3 Ground(Vec2 at)
        {
            Vec3 p = new Vec3(Clamp(at.x, SandMinX, SandMaxX), Clamp(at.y, SandMinY, SandMaxY), 0f);
            p.z = Mission.Scene.GetGroundHeightAtPosition(p) + 0.1f;
            return p;
        }

        protected bool OnFace(Vec3 p)
        {
            PathFaceRecord record = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref record, p, true);
            return record.IsValid();
        }

        protected static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        protected Group? GroupOf(Agent agent)
        {
            if (agent == null) return null;
            if (Contestants.TryGetValue(agent, out Group g)) return g;

            if (agent.RiderAgent != null && Contestants.TryGetValue(agent.RiderAgent, out g)) return g;
            return null;
        }

        protected IEnumerable<KeyValuePair<Agent, Group>> Standing => Contestants.Where(c => c.Key != null && c.Key.IsActive());

        protected static void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot round: {what} failed ({ex.GetType().Name}): {ex.Message}"); }
        }
    }

    public class SotorRoundMusicView : MissionView, IMusicHandler
    {
        private const string MusicCultureId = "vlandia";
        private const float StartDelay = 2f, StartIntensity = 0.5f;
        private float _wait = StartDelay;
        private bool _playing;

        bool IMusicHandler.IsPausable => false;

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            MBMusicManager.Current?.DeactivateCurrentMode();
            MBMusicManager.Current?.ActivateBattleMode();
            MBMusicManager.Current?.OnBattleMusicHandlerInit(this);
        }

        public override void OnMissionScreenFinalize()
        {
            base.OnMissionScreenFinalize();
            MBMusicManager.Current?.DeactivateBattleMode();
            MBMusicManager.Current?.OnBattleMusicHandlerFinalize();
        }

        void IMusicHandler.OnUpdated(float dt)
        {
            if (MBMusicManager.Current == null) return;
            SotorGravemootRound round = SotorGravemootRound.ActiveRound(Mission);
            if (round == null)
            {
                _wait = StartDelay;
                if (!_playing) return;
                _playing = false;
                try { MBMusicManager.Current.ForceStopThemeWithFadeOut(); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot round: stopping the music failed ({ex.GetType().Name}): {ex.Message}"); }
                return;
            }
            if (_playing) return;
            _wait -= dt;
            if (_wait > 0f) return;
            _playing = true;
            try
            {
                var culture = MBObjectManager.Instance.GetObject<CultureObject>(MusicCultureId);

                MBMusicManager.Current.StartTheme(round is SotorGravemootSiege ? MBMusicManager.Current.GetSiegeTheme(culture)
                    : MusicTheme.BattleSmall, StartIntensity);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot round: the music failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [ViewCreatorModule]
    public class SotorGravemootRoundViewCreator
    {
        [ViewMethod(SotorGravemootRound.MissionName)]
        public static MissionView[] OpenRound(Mission mission)
        {
            return new MissionView[]
            {
                new SandBox.View.Missions.MissionCampaignView(),
                ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                ViewCreator.CreateOptionsUIHandler(),
                ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                ViewCreator.CreateMissionMainAgentEquipmentController(mission),
                ViewCreator.CreateMissionAgentLabelUIHandler(mission),

                new MissionItemContourControllerView(),
                ViewCreator.CreateSingleplayerMissionKillNotificationUIHandler(),
                ViewCreator.CreateMissionSpectatorControlView(mission),
                ViewCreator.CreateMissionLeaveView(),
                new SotorRoundMusicView(),

                new SotorRoundScoreView(),
            };
        }
    }

    public static class SotorGravemootRoundCommands
    {
        private const string Usage = "Usage: sotor.gravemoot_round <1-5 or siege/archery/joust/duel/final> [vash, for the duel] [rocks, for the final: you have Nebby's magic rocks; left out, his three do].";

        private static bool Vash(List<string> args) => args != null && args.Any(a => string.Equals(a, "vash", StringComparison.OrdinalIgnoreCase));

        private static SotorGravemootFinal.Rocks RocksIn(List<string> args)
        {
            foreach (string a in args ?? new List<string>())
                if (SotorGravemootFinal.TryRocks(a, out SotorGravemootFinal.Rocks rocks)) return rocks;
            return SotorGravemootFinal.Rocks.Neb;
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("round_siege", "sotor")]
        public static string Siege(List<string> args) => Start(1);

        [CommandLineFunctionality.CommandLineArgumentFunction("gravemoot_round", "sotor")]
        public static string Round(List<string> args)
        {
            if (args == null || args.Count == 0) return Usage;
            string a = args[0];
            if (!int.TryParse(a, out int n) && !SotorGravemootRound.RoundNames.TryGetValue(a, out n)) return Usage;
            SotorGravemootDuel.ForceVashHerself = n == 4 && Vash(args);
            SotorGravemootFinal.ForceRocks = n == 5 ? RocksIn(args) : (SotorGravemootFinal.Rocks?)null;
            return Start(n);
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("round_archery", "sotor")]
        public static string Archery(List<string> args) => Start(2);

        [CommandLineFunctionality.CommandLineArgumentFunction("round_joust", "sotor")]
        public static string Joust(List<string> args) => Start(3);

        [CommandLineFunctionality.CommandLineArgumentFunction("round_duel", "sotor")]
        public static string Duel(List<string> args)
        {
            SotorGravemootDuel.ForceVashHerself = Vash(args);
            return Start(4);
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("round_final", "sotor")]
        public static string Final(List<string> args)
        {
            SotorGravemootFinal.ForceRocks = RocksIn(args);
            return Start(5);
        }

        internal static string Start(int n, SotorGravemootRound made = null)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            if (Mission.Current != null) return "Leave the current scene first (run this from the campaign map).";
            SotorGravemootRound round = made;
            if (round == null)
            {
                if (!SotorGravemootRound.Rounds.TryGetValue(n, out var make)) return Usage;
                round = make();
            }
            SotorGravemootRound.Open(round);
            return $"Gravemoot round {n} in {SotorGravemootPreview.SceneId}. Tab to leave.";
        }
    }
}
