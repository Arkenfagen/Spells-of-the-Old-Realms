using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Conversation.MissionLogics;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootTournament : MissionLogic
    {
        internal const string MissionName = "SotorGravemootTournament";

        internal static SotorGravemootTournament Current { get; private set; }

        private static readonly Vec2 BoxFacing = new Vec2(0f, -1f);
        private const float ArrivalDelay = 1.5f, KeepApartEvery = 1f;

        private const float FinaleDelay = 1f;

        private readonly Dictionary<int, SotorGravemootRound> _rounds;
        private readonly SotorGravemootPreview _box;
        private readonly Dictionary<(BattleSideEnum, uint), Team> _pool = new Dictionary<(BattleSideEnum, uint), Team>();
        private readonly HashSet<Agent> _boxAgents = new HashSet<Agent>();
        private Team _boxTeam;
        private SotorGravemootRound _onSand, _overPending;
        private bool _begun, _startPending, _arrivalTried;
        private float _sinceBegun, _keepApart, _finaleIn = -1f;

        internal int Next { get; private set; }
        internal readonly Dictionary<int, SotorGravemootRound.Group> Winners = new Dictionary<int, SotorGravemootRound.Group>();
        internal readonly HashSet<int> Announced = new HashSet<int>();

        internal bool SaidNotYet;

        internal bool ArrivalPending;

        internal void ElderSitsDown() => Try("the Elder's seat", () => _box?.SitDown(CampaignBehaviors.SotorMentorDialogs.VampireId));

        internal void MortSitsDown() => Try("Mordecai's seat", () => _box?.SendToSeats());

        internal bool ElderRode, ElderWonJoust;
        internal bool? JoustHorse;

        internal bool InBox => _begun && _onSand == null && _overPending == null && !_startPending && _downIn <= 0f && Next >= 1 && Next <= 5;

        internal const float FadeTime = 0.5f;
        private const float BlackTime = 0.4f;
        private float _downIn = -1f, _lightIn = -1f;
        private bool _black;

        internal void ToBlack() => Fade(true);

        private float _yourHealth = -1f;
        private const float KnockedOutShare = 0.1f;

        private void KeepYourWounds(string where)
        {
            Agent you = Agent.Main;
            _yourHealth = you != null && you.IsActive() ? you.Health
                : Math.Max(1f, KnockedOutShare * (Hero.MainHero?.MaxHitPoints ?? 100));
            SotorLog.Info($"Gravemoot tournament: your health {where}: {_yourHealth:0}{(you == null || !you.IsActive() ? " (knocked out)" : "")}.");
        }

        internal void GiveYourWounds(Agent you, string where)
        {
            if (you == null || !you.IsActive() || _yourHealth < 0f) return;
            float was = you.Health;
            you.Health = Math.Max(1f, Math.Min(_yourHealth, you.HealthLimit));
            SotorLog.Info($"Gravemoot tournament: your wounds kept {where}: {was:0} -> {you.Health:0} of {you.HealthLimit:0}.");
        }

        private void InTheBox()
        {
            Mission.IsInventoryAccessible = true;
            Mission.DoesMissionRequireCivilianEquipment = true;
        }

        private void Fade(bool toBlack)
        {
            _black = toBlack;
            try
            {
#if BL13
                var view = Mission.GetMissionBehavior<TaleWorlds.MountAndBlade.View.MissionViews.MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(FadeTime);
                else view?.BeginFadeIn(FadeTime);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(FadeTime);
                else ScreenFadeController.BeginFadeIn(FadeTime);
#endif
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot tournament: the fade {(toBlack ? "out" : "in")} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal int Break => InBox && Next >= 2 ? Next - 1 : 0;

        internal readonly HashSet<int> LichSceneHeard = new HashSet<int>();

        internal bool MortWaitPending, MortWaited;

        internal bool RocksOffered;
        internal SotorGravemootFinal.Rocks RocksWith;

        internal string GiantWeaponYours;
        private float _mortWaitIn = -1f;
        private const float MortWaitDelay = 1.5f;

        internal bool ElderRanted;
        private bool _elderCalls;
        private const float ElderCallReach = 5f;

        internal bool YouWon(int round) => Winners.TryGetValue(round, out var g) && g == SotorGravemootRound.Group.Player;
        internal bool VashWon(int round) => Winners.TryGetValue(round, out var g) && g == SotorGravemootRound.Group.VashChampion;

        internal bool WraithWon(int round) => round == 1 && Winners.TryGetValue(round, out var g) && g == SotorGravemootRound.Group.Other;

        internal bool VashLostJoust => Winners.ContainsKey(3) && !VashWon(3);
        internal bool VashDueled, YouOutlastedVash;

        internal bool VashTaunted;

        internal void VashKillsServant()
        {
            bool struck = false;
            Try("Vashti's blow", () => struck = _box != null && _box.Strike(CampaignBehaviors.SotorMentorHeroes.VeiledLichId,
                SotorGravemootPreview.ServantId, KillServant));
            if (!struck) KillServant();
        }

        private void KillServant()
        {
            Agent servant = AgentOf(SotorGravemootPreview.ServantId);
            if (servant == null) return;
            Agent vash = AgentOf(CampaignBehaviors.SotorMentorHeroes.VeiledLichId);
            var blow = new Blow(vash?.Index ?? servant.Index)
            {
                DamageType = DamageTypes.Cut,
                BaseMagnitude = 10000f,
                InflictedDamage = 10000,
                GlobalPosition = servant.Position,
                DamagedPercentage = 1f,
            };

            servant.SetMortalityState(Agent.MortalityState.Mortal);
            servant.Die(blow, Agent.KillInfo.Invalid);
            SotorLog.Info("Gravemoot tournament: Vashti lost the joust; her servant is dead.");
        }

        private SotorGravemootTournament(int startRound, SotorGravemootPreview box, Dictionary<int, SotorGravemootRound> rounds)
        {
            Next = startRound;
            _box = box;
            _rounds = rounds;
            ArrivalPending = startRound == 1;
            _tab = TabNext;
            TabNext = false;
        }

        internal static bool TabNext;
        private readonly bool _tab;

        public override InquiryData OnEndMissionRequest(out bool canPlayerLeave)
        {
            canPlayerLeave = _tab;
            return null;
        }

        public static Mission Open(int startRound = 1)
        {
            startRound = Math.Max(1, Math.Min(5, startRound));

            CampaignBehaviors.SotorMentorHeroes.Lich();
            CampaignBehaviors.SotorMentorHeroes.Visitor();
            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Vash();
            CampaignBehaviors.SotorMentorHeroes.Champion();

            CampaignBehaviors.SotorMentorHeroes.Count();
            CampaignBehaviors.SotorMentorHeroes.Wraith();

            CampaignBehaviors.SotorMentorHeroes.TournamentMaster();
            var rounds = new Dictionary<int, SotorGravemootRound>();
            foreach (var make in SotorGravemootRound.Rounds.OrderBy(r => r.Key)) rounds[make.Key] = make.Value();

            var box = new SotorGravemootPreview { WaitForArrival = startRound == 1 };
            var host = new SotorGravemootTournament(startRound, box, rounds);
            foreach (SotorGravemootRound round in rounds.Values) round.Host = host;
            var extra = new List<MissionBehavior> { new MissionConversationLogic(), new AgentHumanAILogic(), box, host };
            extra.AddRange(rounds.Values);
            SotorLog.Info($"Gravemoot tournament: opening at round {startRound}.");

            return SotorSceneTourMission.Open(SotorGravemootPreview.VipBox, MissionName, SotorGravemootMarket.AtNightNoWinter, extra.ToArray());
        }

        internal static void EnterFromMarket()
        {
            Quests.SotorGravemootQuest.Entered();
            SotorNextFrame.Run(() =>
            {
                try { Mission.Current?.EndMission(); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot tournament: leaving the market failed ({ex.GetType().Name}): {ex.Message}"); }
                AfterMission(() => Open(1), "the tournament");
            });
        }

        internal static void AfterMission(Action open, string what, int tries = 0)
        {
            SotorNextFrame.Run(() =>
            {
                if (Mission.Current != null)
                {
                    if (tries < 600) AfterMission(open, what, tries + 1);
                    else SotorLog.Warn($"Gravemoot tournament: {what} not opened, the last scene never closed.");
                    return;
                }
                try { open(); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot tournament: {what} failed to open ({ex.GetType().Name}): {ex.Message}"); }
            });
        }

        protected override void OnEndMission()
        {
            if (_black) Fade(false);
            base.OnEndMission();
            if (Current == this) Current = null;
        }

        internal Agent AgentOf(string characterId)
        {
            Agent a = _box?.AgentOf(characterId);
            return a != null && a.IsActive() ? a : null;
        }

        public override void OnMissionTick(float dt)
        {
            if (!_begun)
            {

                if (!_box.Filled) return;
                _begun = true;
                Try("the start", Begin);
                return;
            }
            _sinceBegun += dt;
            if (_lightIn > 0f)
            {
                _lightIn -= dt;
                if (_lightIn <= 0f) Fade(false);
            }
            if (_overPending != null)
            {
                SotorGravemootRound over = _overPending;
                _overPending = null;
                Try("the way back up", () => BackUp(over));
                if (_black) _lightIn = BlackTime;
                return;
            }
            if (_downIn > 0f)
            {
                _downIn -= dt;
                if (_downIn > 0f) return;
                Try("the way down", GoDown);
                _lightIn = BlackTime;
                return;
            }
            if (_finaleIn > 0f)
            {
                _finaleIn -= dt;
                if (_finaleIn <= 0f) Try("the finale", Finale);
                return;
            }
            if (_startPending && !Talking)
            {
                _startPending = false;
                Fade(true);
                _downIn = FadeTime;
                return;
            }
            _keepApart -= dt;
            if (_keepApart <= 0f)
            {
                _keepApart = KeepApartEvery;
                Try("the box's peace", KeepBoxApart);
            }

            if (_mortWaitIn > 0f && !Talking && Agent.Main != null && Agent.Main.IsActive())
            {
                _mortWaitIn -= dt;
                if (_mortWaitIn <= 0f)
                {
                    Agent mort = AgentOf(CampaignBehaviors.SotorMentorDialogs.LichId);
                    if (mort == null) MortWaitPending = false;
                    else
                    {
                        Try("the talks", OnlyTheMasterTalks);
                        StartTalk(mort, "Mordecai's word before the final");
                    }
                }
            }
            if (_elderCalls && !Talking && Agent.Main != null && Agent.Main.IsActive())
            {
                Agent elder = AgentOf(CampaignBehaviors.SotorMentorDialogs.VampireId);
                if (elder == null || ElderRanted || _box == null || !_box.Ranting(CampaignBehaviors.SotorMentorDialogs.VampireId)) _elderCalls = false;
                else if (elder.Position.AsVec2.DistanceSquared(Agent.Main.Position.AsVec2) < ElderCallReach * ElderCallReach)
                {
                    _elderCalls = false;
                    StartTalk(elder, "the Elder's rant (he calls you over)");
                }
            }
            if (ArrivalPending && !_arrivalTried && _sinceBegun >= ArrivalDelay && !Talking && Agent.Main != null && Agent.Main.IsActive()
                && (!_box.WaitForArrival || YouNearTheArrival()))
            {
                _arrivalTried = true;
                Agent master = AgentOf(SotorGravemootPreview.MasterId);

                if (master == null || AgentOf(CampaignBehaviors.SotorMentorDialogs.VisitingLichId) == null
                    || AgentOf(CampaignBehaviors.SotorMentorDialogs.LichId) == null)
                {
                    ArrivalPending = false;
                    return;
                }
                StartTalk(master, "the arrival in the VIP box");
            }
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private const float ArrivalReach = 2.5f;

        private bool YouNearTheArrival()
        {
            Vec3 you = Agent.Main.Position;
            foreach (string id in new[] { SotorGravemootPreview.MasterId, CampaignBehaviors.SotorMentorDialogs.VisitingLichId, CampaignBehaviors.SotorMentorDialogs.LichId })
            {
                Agent a = AgentOf(id);
                if (a != null && a.Position.DistanceSquared(you) < ArrivalReach * ArrivalReach) return true;
            }
            return false;
        }

        internal void ArrivalHeard()
        {
            ArrivalPending = false;
            Try("the walk to the chairs", () => _box?.SendToSeats());
        }

        private void Begin()
        {
            Current = this;
            _boxTeam = Mission.PlayerTeam;
            NoteBox();
            Try("the talks", OnlyTheMasterTalks);

            if (Next > 1) SotorGravemootRound.RemoveSiegeFrom(Mission);
            Try("the troll's gate", () => SotorGravemootRound.SetTrollGate(Mission, false));
            if (Next == 4) Try("the magical barriers", () => Mission.GetMissionBehavior<SotorGravemootDuel>()?.RaiseBarriers());

            if (Next == 1) Try("the palisade's torches", () => SotorSiegeWallTorches.Light(Mission));
            InTheBox();
            SotorLog.Info($"Gravemoot tournament: in the VIP box, {_boxAgents.Count} in the box, round {Next} next.");
        }

        private void NoteBox()
        {
            _boxAgents.Clear();
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || a == Agent.Main) continue;
                _boxAgents.Add(a);
                Try("a VIP's safety", () => a.SetMortalityState(Agent.MortalityState.Invulnerable));
            }
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            HarmonyLib.AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        private static readonly string[] BreakTalkers =
        {
            CampaignBehaviors.SotorMentorDialogs.LichId, CampaignBehaviors.SotorMentorDialogs.VisitingLichId,
            CampaignBehaviors.SotorMentorHeroes.VeiledLichId, CampaignBehaviors.SotorMentorDialogs.VampireId,
            SotorGravemootPreview.CountId, SotorGravemootPreview.WraithId,
        };

        private void OnlyTheMasterTalks()
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk == null) return;
            HashSet<Agent> closed = Uninteractable(talk);
            var open = new HashSet<Agent>();
            Agent master = AgentOf(SotorGravemootPreview.MasterId);
            if (master != null) open.Add(master);
            if (Break > 0)
                foreach (string id in BreakTalkers)
                {
                    Agent a = AgentOf(id);
                    if (a != null) open.Add(a);
                }
            else if (Next == 1)

                foreach (string id in BreakTalkers)
                {
                    Agent a = AgentOf(id);
                    if (a != null) open.Add(a);
                }
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || a == Agent.Main || !a.IsHuman) continue;
                if (open.Contains(a)) closed.Remove(a);
                else closed.Add(a);
            }
        }

        private void KeepBoxApart()
        {
            Try("the talks", OnlyTheMasterTalks);
            if (_boxTeam == null) return;
            foreach (Team team in Mission.Teams)
            {
                if (team == null || team == _boxTeam) continue;
                if (team.IsEnemyOf(_boxTeam)) team.SetIsEnemyOf(_boxTeam, false);
                if (_boxTeam.IsEnemyOf(team)) _boxTeam.SetIsEnemyOf(team, false);
            }
        }

        internal Team PooledTeam(BattleSideEnum side, uint color, uint color2, Banner banner)
        {
            var key = (side, color);
            if (!_pool.TryGetValue(key, out Team team) || team == null)
            {
                team = Mission.Teams.Add(side, color, color2, banner, false, false, true);
                _pool[key] = team;
            }
            foreach (Team other in _pool.Values)
            {
                if (other == team) continue;
                bool enemies = other.Side != team.Side;
                team.SetIsEnemyOf(other, enemies);
                other.SetIsEnemyOf(team, enemies);
            }
            if (_boxTeam != null)
            {
                team.SetIsEnemyOf(_boxTeam, false);
                _boxTeam.SetIsEnemyOf(team, false);
            }
            return team;
        }

        private void StartTalk(Agent with, string what)
        {
            try
            {
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(with, false);
                SotorLog.Info($"Gravemoot tournament: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot tournament: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal void RequestStart()
        {
            if (!InBox) return;
            _startPending = true;
        }

        private void GoDown()
        {
            if (!_rounds.TryGetValue(Next, out SotorGravemootRound round)) return;
            ElderSitsDown();
            Try("the chairs", () => _box?.SeatAllNow());
            NoteBox();
            KeepYourWounds("going down");
            Agent you = Agent.Main;
            SotorGravemootPreview.LeaveSeatAndFade(you, false);
            _onSand = round;
            round.Arm();
            SotorLog.Info($"Gravemoot tournament: round {Next} begins; you go down to the sand.");
        }

        internal static string SweepTheSand(Mission mission)
        {
            if (mission == null) return "nothing swept";
            int bodies = 0, items = 0;
            try { bodies = mission.AllAgents.Count(a => a != null && !a.IsActive() && a.AgentVisuals != null); } catch { }
            try { mission.ClearCorpses(false); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot tournament: the bodies could not be cleared ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                foreach (SpawnedItemEntity s in mission.MissionObjects.OfType<SpawnedItemEntity>().ToList())
                {
                    if (s == null || !s.CreatedAtRuntime || s.IsRemoved || s.HasUser) continue;
                    s.GameEntity.Remove(80);
                    items++;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot tournament: the dropped weapons could not be cleared ({ex.GetType().Name}): {ex.Message}"); }
            int left = 0;
            try { left = mission.AllAgents.Count(a => a != null && !a.IsActive() && a.AgentVisuals != null); } catch { }
            return $"the sand swept ({bodies} bod{(bodies == 1 ? "y" : "ies")} before, {left} after; {items} dropped item(s))";
        }

        internal void RoundOver(SotorGravemootRound round)
        {
            if (round != _onSand) return;
            _overPending = round;
        }

        private void BackUp(SotorGravemootRound round)
        {
            int n = Next;
            SotorGravemootRound.Group winner = round.Winner ?? SotorGravemootRound.Group.Other;
            Winners[n] = winner;
            Try("the journal's round", () => Quests.SotorGravemootQuest.RoundDone(n, winner == SotorGravemootRound.Group.Player));
            _onSand = null;
            KeepYourWounds("coming back up");
            int cleared = 0;
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || _boxAgents.Contains(a)) continue;
                try
                {
                    SotorGravemootPreview.LeaveSeatAndFade(a, true);
                    cleared++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot tournament: {a.Character?.StringId} could not leave the sand ({ex.GetType().Name}): {ex.Message}");
                }
            }
            string swept = SweepTheSand(Mission);
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            Mission.PlayerTeam = _boxTeam;
            InTheBox();

            if (n == 1) SotorGravemootRound.RemoveSiegeFrom(Mission);
            Next = n + 1;

            if (Next == 4) Try("the magical barriers", () => Mission.GetMissionBehavior<SotorGravemootDuel>()?.RaiseBarriers());
            SaidNotYet = false;
            SotorLog.Info($"Gravemoot tournament: round {n} over, won by {winner}; {cleared} cleared off the sand, {swept}; round {Next} next.");
            if (n >= 5)
            {
                _finaleIn = FinaleDelay;
                return;
            }
            SpawnYouInBox();

            if (n == 1)
            {
                Try("the Elder's heckling", () => _box.StandUp(CampaignBehaviors.SotorMentorDialogs.VampireId, BoxFacing));
                _elderCalls = true;
            }
            if (n == 4)
            {
                MortWaitPending = true;
                _mortWaitIn = MortWaitDelay;

                Try("Mordecai on his feet", () => _box.StandBefore(CampaignBehaviors.SotorMentorDialogs.LichId, SotorGravemootPreview.VipBox.Spawn, BoxFacing));
            }
        }

        private void SpawnYouInBox()
        {
            Vec3 at = SotorGravemootPreview.VipBox.Spawn + new Vec3(0f, 0f, 0.3f);
            Agent you = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                .Team(_boxTeam)
                .InitialPosition(at)
                .InitialDirection(BoxFacing)
                .NoHorses(true)
                .CivilianEquipment(true)
                .Controller(AgentControllerType.Player));
            you.FadeIn();
            GiveYourWounds(you, "in the box");
        }

        private void Finale()
        {
            SotorGravemootRound.Group final = Winners.TryGetValue(5, out var w) ? w : SotorGravemootRound.Group.Other;
            SotorGravemootMarket.PendingResult = final == SotorGravemootRound.Group.Player ? SotorGravemootMarket.Result.YouWon
                : final == SotorGravemootRound.Group.VashChampion ? SotorGravemootMarket.Result.VashWon
                : SotorGravemootMarket.Result.NebWon;
            SotorGravemootMarket.PendingRocks = RocksWith == SotorGravemootFinal.Rocks.You;
            SotorGravemootMarket.PendingGiant = final == SotorGravemootRound.Group.Player ? GiantWeaponYours : null;

            if (VashDueled && YouWon(4))
                CampaignBehaviors.SotorMythicPathBehavior.Current?.SetFlag(CampaignBehaviors.SotorMythicPathBehavior.KGmHumbledVash, true);
            SotorLog.Info($"Gravemoot tournament: over; the final went to {final}, the result {SotorGravemootMarket.PendingResult}"
                          + $"{(SotorGravemootMarket.PendingRocks ? ", Nebby's rocks yours to keep" : "")}; to the market.");

            SotorGravemootMarket.ChainNext = true;
            ReleaseSeats();
            bool ended = false;
            for (int attempt = 1; attempt <= 2 && !ended; attempt++)
            {
                try
                {
                    Mission.EndMission();
                    ended = true;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot tournament: the end failed, try {attempt} ({ex.GetType().Name}): {ex.Message}");
                    ReleaseSeats();
                }
            }
            AfterMission(() => SotorGravemootMarket.Open(), "the market's result");
            if (!ended) Try("you back in the box", SpawnYouInBox);
        }

        private void ReleaseSeats()
        {
            int let = 0;
            foreach (Agent agent in Mission.Agents.ToList())
            {
                if (agent == null || !agent.IsActive() || agent.CurrentlyUsedGameObject == null) continue;
                try
                {
                    agent.StopUsingGameObject(false);
                    let++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot tournament: {agent.Character?.StringId} could not leave his seat ({ex.GetType().Name}): {ex.Message}");
                }
            }
            if (let > 0) SotorLog.Info($"Gravemoot tournament: {let} let go of their seats before the end.");
        }

        private static void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot tournament: {what} failed ({ex.GetType().Name}): {ex.Message}"); }
        }
    }

    [ViewCreatorModule]
    public class SotorGravemootTournamentViewCreator
    {
        [ViewMethod(SotorGravemootTournament.MissionName)]
        public static MissionView[] OpenTournament(Mission mission)
        {
            return new MissionView[]
            {
                new SandBox.View.Missions.MissionCampaignView(),

                new SandBox.View.Missions.MissionSingleplayerViewHandler(),
                new SandBox.View.Missions.MissionConversationCameraView(),
                SandBox.View.SandBoxViewCreator.CreateMissionConversationView(mission),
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

    public static class SotorGravemootTournamentCommand
    {
        private const string Usage = "Usage: sotor.gravemoot_tournament [first round 1-5] [rocks: you have Nebby's magic rocks in the final; left out, the box decides].";

        [CommandLineFunctionality.CommandLineArgumentFunction("gravemoot_tournament", "sotor")]
        public static string Tournament(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            if (Mission.Current != null) return "Leave the current scene first (run this from the campaign map).";
            int first = 1;
            SotorGravemootFinal.Rocks? rocks = null;
            foreach (string a in args ?? new List<string>())
            {
                if (int.TryParse(a, out int n)) first = n;
                else if (SotorGravemootFinal.TryRocks(a, out SotorGravemootFinal.Rocks r)) rocks = r;
                else return Usage;
            }
            first = Math.Max(1, Math.Min(5, first));
            SotorGravemootFinal.ForceRocks = rocks;

            SotorGravemootTournament.TabNext = true;
            SotorGravemootTournament.Open(first);
            return $"The Grand Gravemoot from round {first}, in the VIP box: talk to the Arena Master. Tab to leave."
                   + (rocks != null ? $" Nebby's magic rocks in the final: {rocks}." : "");
        }
    }
}
