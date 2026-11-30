using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SandBox.Objects.Usables;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorRedWedding : MissionLogic
    {
        internal const string MissionName = "SotorRedWedding";
        internal const string SceneId = "sotor_red_wedding";
        private const string Levels = "civilian level_3";
        internal static SotorRedWedding Current;

        private static readonly Vec3 GroomDefault = new Vec3(30.9f, 30.7f, 0.2f);
        private static readonly Vec3 BrideSpotDefault = new Vec3(31.7f, 30.7f, 0.2f);
        private const string GroomMark = "sp_player_vows", BrideMark = "sp_spouse";
        private Vec3 Groom = GroomDefault, BrideSpot = BrideSpotDefault;
        private Vec2 _groomFace = Vec2.Invalid, _brideFace = Vec2.Invalid;

        private void ReadVowMarks()
        {
            bool Mark(string name, ref Vec3 at, ref Vec2 face)
            {
                GameEntity e = null;
                try { e = Mission.Scene.FindEntityWithName(name); } catch { }
                if (e == null) return false;
                MatrixFrame f = e.GetGlobalFrame();
                at = f.origin;
                Vec2 fwd = f.rotation.f.AsVec2;
                if (fwd.LengthSquared > 0.01f) face = fwd.Normalized();
                return true;
            }
            bool g = Mark(GroomMark, ref Groom, ref _groomFace), b = Mark(BrideMark, ref BrideSpot, ref _brideFace);
            SotorLog.Info($"Red Wedding: the vows' marks: you {(g ? $"at {GroomMark} ({Groom.x:0.0}, {Groom.y:0.0})" : "at the default spot (" + GroomMark + " MISSING)")}, "
                          + $"the bride {(b ? $"at {BrideMark} ({BrideSpot.x:0.0}, {BrideSpot.y:0.0})" : "at the default spot (" + BrideMark + " MISSING)")}.");
        }

        private static readonly Vec3 PriestSpot = new Vec3(31.3f, 33.15f, 0.2f);
        private static readonly Vec3 Vestibule = new Vec3(31.3f, 13.6f, 0.2f);
        private static readonly Vec3 HallMiddle = new Vec3(31.3f, 25.0f, 0.2f);
        private const float HallX = 31.3f, HighSeatsY = 34.4f;

        private const int MostClan = 18, MostGuards = 20, MostUpper = 12, MostCrossbows = 10, MostLords = 10;

        private const int WaveSize = 16, Waves = 8, NextWhenLeft = 3;

        private const float FirstWave = 2f, MinWaveGap = 4f, MaxWaveGap = 18f;
        private int _wavesSent;
        private float _nextWaveAt = -1f, _fightStartAt = -1f, _lastWaveAt = -1f;
        private bool _wavesDone;

        private static readonly (string Id, int Count)[] Retinue =
        {
            ("sotor_blood_dragon", 8), ("sotor_blood_dragon_knight", 6), ("sotor_blood_exemplar", 2),
        };

        internal enum Beat { None, Feast, Vows, Fighting, Silent, AfterTalk, Leaving, Lost }
        internal Beat Phase { get; private set; } = Beat.None;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        private readonly Settlement _seat;
        private Kingdom _realm;
        private Clan _clan;
        private Hero _kingHero, _brideHero;
        private Agent _player, _king, _bride, _priest, _noble, _elder, _countess, _rowan;
        private Team _ours, _theirs;
        private readonly List<Agent> _clanAgents = new List<Agent>();
        private readonly List<Agent> _guards = new List<Agent>();
        private readonly List<Agent> _guests = new List<Agent>();
        private readonly List<Agent> _allies = new List<Agent>();
        private readonly List<(Agent agent, StandingPoint seat)> _seated = new List<(Agent, StandingPoint)>();
        private readonly HashSet<Hero> _slain = new HashSet<Hero>();
        private readonly HashSet<Agent> _downed = new HashSet<Agent>();
        private readonly List<Agent> _stepOut = new List<Agent>();
        private SotorElderFury _elderFury;
        private float _timer, _seatCheck, _barkAt = -1f;
        private int _schism;

        private readonly HashSet<string> _asked = new HashSet<string>();
        private bool _vowsAsked, _vowsTalked, _wasTalking;

        private const float TreacheryGap = 0.5f;

        private float _treacheryAt = -1f;

        private const float ElderShoutAfter = 1.8f, NobleCryAfter = 3.6f;
        private float _elderShoutAt = -1f;
        private readonly HashSet<Agent> _dancers = new HashSet<Agent>(), _servers = new HashSet<Agent>();

        private const float HighTableFrontY = 34.32f, GreetReach = 1.6f, HighTableWest = 27.6f, HighTableEast = 35.0f;
        private bool _greetPending, _greetTried;
        internal static bool Greeting => Current != null && Current._greetPending;
        internal static void Greeted() { if (Current != null) Current._greetPending = false; }

        private void GreetAtHighTable()
        {
            if (_greetTried || Asked("king") || Talking || _player == null || !_player.IsActive()) return;
            Vec3 at = _player.Position;
            if (at.z > 2f || at.y < HighTableFrontY - GreetReach || at.x < HighTableWest || at.x > HighTableEast) return;
            _greetTried = true;
            if (_king == null || !_king.IsActive()) return;
            bool noble = _noble != null && _noble.IsActive() && !Asked("noble");
            _greetPending = noble;
            Talk(noble ? _noble : _king, noble ? "the high table's greeting (his friend, then the king)" : "the king's greeting");
        }

        internal static bool Asked(string key) => Current != null && Current._asked.Contains(key);
        internal static void Ask(string key) => Current?._asked.Add(key);
        internal static void BeginVows() { if (Current != null && Current.Phase == Beat.Feast) Current._vowsAsked = true; }
        internal static bool IsDancer(Agent a) => a != null && Current != null && Current._dancers.Contains(a);
        internal static bool IsServer(Agent a) => a != null && Current != null && Current._servers.Contains(a);
        internal static bool IsGuest(Agent a) =>
            a != null && Current != null && (Current._guests.Contains(a) || Current._crowd.Contains(a)) && !IsDancer(a) && !IsServer(a);

        private readonly List<StandingPoint> _freeSeats = new List<StandingPoint>();

        private StandingPoint NextFreeSeat()
        {
            while (_freeSeats.Count > 0)
            {
                StandingPoint s = _freeSeats[0];
                _freeSeats.RemoveAt(0);
                if (s != null && !s.HasUser && !_seated.Any(x => x.seat == s)) return s;
            }
            return null;
        }

        private CultureObject _folk;
        private CultureObject Folk
        {
            get
            {
                if (_folk != null) return _folk;
                foreach (CultureObject c in new[] { _seat?.Culture, _realm?.Culture, _clan?.Culture, MBObjectManager.Instance.GetObject<CultureObject>("vlandia") })
                    if (c?.Townsman != null && c.Townswoman != null && !c.Townsman.IsFemale && c.Townswoman.IsFemale) return _folk = c;
                return _folk = _seat?.Culture ?? _clan?.Culture;
            }
        }

        private CultureObject GuardCulture() =>
            new[] { _seat?.Culture, _realm?.Culture, _clan?.Culture }.FirstOrDefault(c => c != null && Tree(c).Count > 0) ?? _clan?.Culture;

        private static Equipment RandomCivilian(CharacterObject who)
        {
            try
            {
                var list = who?.CivilianEquipments?.Where(e => e != null).ToList();
                if (list == null || list.Count == 0) return null;
                return new Equipment(list[MBRandom.RandomInt(list.Count)]);
            }
            catch { return null; }
        }

        internal static Agent KingAgent => Current?._king;
        internal static Agent BrideAgent => Current?._bride;
        internal static Agent PriestAgent => Current?._priest;
        internal static Agent NobleAgent => Current?._noble;
        internal static Agent ElderAgent => Current?._elder;
        internal static Agent CountessAgent => Current?._countess;
        internal static Agent RowanAgent => Current?._rowan;
        internal static string BrideName => Current?._brideHero?.Name?.ToString() ?? "";

        private readonly HashSet<Agent> _ourLords = new HashSet<Agent>(), _theirLords = new HashSet<Agent>();
        internal static bool IsOurLord(Agent a) => a != null && Current != null && Current._ourLords.Contains(a);
        internal static bool IsTheirLord(Agent a) => a != null && Current != null && Current._theirLords.Contains(a);

        private void Talkable(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Remove(a);
        }

        internal static void Now() { if (Current != null && Current.Phase == Beat.Vows) Current.SpringTheTrap(); }

        internal static void CountessToBats() { var w = Current; if (w != null && w._bats == null && w._batsAt <= 0f) w._batsAt = w.Mission.CurrentTime + BatsDelay; }
        internal static void CountessFlees() => Current?.Flee();

        private const string BatsPrefab = "bats_vfx", BatsSound = "sotor_bats_loop", MistFog = "mistwalk_base";
        private const float FleeMost = 20f, BatsDelay = 1.6f, BatsSpeed = 6f, BatsHeight = 1.2f;
        private TaleWorlds.Engine.GameEntity _bats;
        private SoundEvent _batsSound;
        private bool _fleeing;
        private float _fleeUntil, _batsAt;
        private MatrixFrame _batsFrame;

        private void ToBats()
        {
            Agent c = _countess;
            _batsAt = 0f;
            if (c == null || !c.IsActive() || _bats != null) return;
            try { c.SetMaximumSpeedLimit(0f, false); } catch { }
            try { c.AgentVisuals?.SetVisible(false); } catch { }
            _batsFrame = new MatrixFrame(c.LookRotation, c.GetChestGlobalPosition());
            try { _bats = TaleWorlds.Engine.GameEntity.Instantiate(Mission.Scene, BatsPrefab, _batsFrame); } catch { }
            try { c.GetComponent<SOTOR.AbilitySystem.StatusEffects.StatusEffectComponent>()?.RunStatusEffect(MistFog, c, FleeMost + 10f, false); } catch { }
            try
            {
                int id = SoundEvent.GetEventIdFromString(BatsSound);
                if (id >= 0)
                {
                    _batsSound = SoundEvent.CreateEvent(id, Mission.Scene);
                    _batsSound?.SetPosition(c.Position);
                    _batsSound?.Play();
                }
            }
            catch { }
            SotorLog.Info($"Red Wedding: the Countess bursts into bats ({(_bats != null ? BatsPrefab : "no " + BatsPrefab)}).");
        }

        private void Flee()
        {
            Agent c = _countess;
            if (c == null || !c.IsActive() || _fleeing) return;
            if (_bats == null) ToBats();
            try
            {
                var cm = Campaign.Current?.ConversationManager;
                if (cm != null && cm.ConversationAgents.Contains(c) && cm.ConversationAgents.Count > 1) cm.RemoveConversationAgent(c);
            }
            catch (Exception ex) { SotorLog.Warn($"Red Wedding: the Countess could not leave the talk ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                c.SetMortalityState(Agent.MortalityState.Invulnerable);
                c.Formation = null;
                c.SetMaximumSpeedLimit(0f, false);
            }
            catch { }
            _fleeing = true;
            _fleeUntil = Mission.CurrentTime + FleeMost;
            SotorLog.Info("Red Wedding: the Countess's bats fly for the hall's entrance.");
        }

        private void TickFlight(float dt)
        {
            if (_batsAt > 0f && Mission.CurrentTime >= _batsAt) ToBats();
            if (_bats == null) return;
            Agent c = _countess;
            if (!_fleeing)
            {
                if (c == null || !c.IsActive()) { EndFlight(c); return; }
                _batsFrame.origin = c.GetChestGlobalPosition();
                try { _bats.SetGlobalFrame(_batsFrame); } catch { }
                try { _batsSound?.SetPosition(_batsFrame.origin); } catch { }
                return;
            }
            if (c != null && c.IsActive() && !InTalk(c))
            {
                try { c.FadeOut(true, true); } catch { }
            }
            Vec3 to = Ground(Vestibule) + new Vec3(0f, 0f, BatsHeight);
            Vec3 step = to - _batsFrame.origin;
            float left = step.Length, move = BatsSpeed * dt;
            if (left <= move + 0.05f || Mission.CurrentTime > _fleeUntil) { EndFlight(c); return; }
            step.Normalize();
            _batsFrame.origin += step * move;
            try { _batsFrame.rotation = Mat3.CreateMat3WithForward(step); } catch { }
            try { _bats.SetGlobalFrame(_batsFrame); } catch { }
            try { _batsSound?.SetPosition(_batsFrame.origin); } catch { }
        }

        private static bool InTalk(Agent a)
        {
            var cm = Campaign.Current?.ConversationManager;
            return cm != null && cm.IsConversationInProgress && cm.ConversationAgents.Contains(a);
        }

        private void EndFlight(Agent c)
        {
            try { _bats?.Remove(0); } catch { }
            _bats = null;
            try { _batsSound?.Stop(); _batsSound?.Release(); } catch { }
            _batsSound = null;
            try { if (c != null && c.IsActive()) c.FadeOut(true, true); } catch { }
            _fleeing = false;
            SotorLog.Info("Red Wedding: the Countess is gone through the hall's entrance.");
        }

        internal static bool SparesHero(BasicCharacterObject c)
        {
            var w = Current;
            if (w == null || c == null || w.Mission == null || !ReferenceEquals(w.Mission, Mission.Current)) return false;
            return c == w._elder?.Character || c == w._countess?.Character || c == w._rowan?.Character;
        }

        private const string DoorSound = "sotor_wedding_door";
        internal static void DoorsClose()
        {
            if (Current == null) return;
            try
            {
                SotorSound.Play2D(DoorSound, DoorSound + ".ogg", "SOTOR_Mythic");
                SotorLog.Info("Red Wedding: \"Close the doors, dear.\": the doors slam.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: the doors' sound failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
        internal static void ChooseWay(int schism) { if (Current != null) Current._schism = schism; }

        private Clan _brideHouse;
        private bool _vowed;

        internal static void Vows() => Current?.WedNow();

        private void WedNow()
        {
            if (_vowed) return;
            _vowed = true;
            Hero me = Hero.MainHero, bride = _brideHero;
            try
            {
                if (me == null || bride == null || !bride.IsAlive) { SotorLog.Warn("Red Wedding: the vows: no bride to wed."); return; }
                if (me.Spouse == bride) { SotorLog.Info($"Red Wedding: the vows: {bride.Name} is already your spouse."); return; }
                if (me.Spouse != null || bride.Spouse != null)
                {
                    SotorLog.Warn($"Red Wedding: the vows: not wed ({(me.Spouse != null ? "you are wed to " + me.Spouse.Name : bride.Name + " is wed to " + bride.Spouse?.Name)}).");
                    return;
                }

                _brideHouse = bride.Clan;
                bool wed = CampaignBehaviors.SotorBloodEnd.Wed(me, bride, "at the priest's word");
                if (wed)
                    SotorLog.Info($"Red Wedding: the vows: {me.Name} and {bride.Name} are wed at the priest's word (she left {_brideHouse?.Name} for {bride.Clan?.Name}).");
                else
                    SotorLog.Warn($"Red Wedding: the vows: still not wed ({CampaignBehaviors.SotorBloodEnd.WhyNoMarriage(me, bride)}); tried again after the fight and on the map.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: the vows failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        internal static Kingdom PickRealm()
        {
            Kingdom mine = Hero.MainHero?.Clan?.Kingdom;
            if (mine != null && mine.RulingClan != null && mine.RulingClan != Clan.PlayerClan && !mine.IsEliminated) return mine;

            if (mine != null && mine.RulingClan == Clan.PlayerClan && CampaignBehaviors.SotorBloodPath.Flag(CampaignBehaviors.SotorRoyalCourtship.KKingRoad))
            {
                Kingdom theirs = CampaignBehaviors.SotorRoyalCourtship.TargetRealm;
                return theirs != null && !theirs.IsEliminated ? theirs : null;
            }
            return Kingdom.All.Where(k => k != null && !k.IsEliminated && k.RulingClan != null && k.RulingClan != Clan.PlayerClan && k != mine)
                .OrderByDescending(k => k.CurrentTotalStrength).FirstOrDefault();
        }

        private const string SeatPrefix = "bp_wedding_at:";

        internal static Settlement Seat
        {
            get
            {
                var r = CampaignBehaviors.SotorMythicPathBehavior.Current;
                if (r != null)
                    foreach (var kv in r.CountersStartingWith(SeatPrefix))
                        if (kv.Value > 0)
                        {
                            Settlement s = Settlement.Find(kv.Key.Substring(SeatPrefix.Length));
                            if (s != null) return s;
                        }
                return PickSeat();
            }
        }

        internal static bool SeatFixed
        {
            get
            {
                var r = CampaignBehaviors.SotorMythicPathBehavior.Current;
                return r != null && r.CountersStartingWith(SeatPrefix).Any(kv => kv.Value > 0);
            }
        }

        private static Settlement RandomSeat()
        {
            Hero bride = SotorBloodPath.Bride();
            Clan clan = bride?.Clan != null && bride.Clan.Kingdom?.RulingClan == bride.Clan ? bride.Clan : PickRealm()?.RulingClan;
            if (clan == null) return null;
            var towns = clan.Settlements.Where(s => s != null && s.IsTown && !s.IsUnderSiege).ToList();
            if (towns.Count == 0) towns = clan.Settlements.Where(s => s != null && s.IsCastle && !s.IsUnderSiege).ToList();
            return towns.Count > 0 ? towns[MBRandom.RandomInt(towns.Count)] : PickSeat();
        }

        internal static bool MayHostAt(Settlement s)
        {
            Kingdom realm = PickRealm();
            if (s == null || realm == null || s.MapFaction != realm || s.IsUnderSiege) return false;
            if (s.IsTown) return true;
            return s.IsCastle && !realm.Settlements.Any(x => x != null && x.IsTown);
        }

        internal static Settlement FixSeatAt(Settlement s)
        {
            var r = CampaignBehaviors.SotorMythicPathBehavior.Current;
            if (r == null || s == null) return s;
            foreach (var kv in r.CountersStartingWith(SeatPrefix).ToList()) r.SetValue(kv.Key, 0);
            r.SetValue(SeatPrefix + s.StringId, 1);
            SotorLog.Info($"Red Wedding: the wedding is hosted at {s.Name} ({s.StringId}), your choice.");
            return s;
        }

        internal static Settlement FixSeat()
        {
            var r = CampaignBehaviors.SotorMythicPathBehavior.Current;
            Settlement s = RandomSeat();
            if (r == null || s == null) return s;
            foreach (var kv in r.CountersStartingWith(SeatPrefix).ToList()) r.SetValue(kv.Key, 0);
            r.SetValue(SeatPrefix + s.StringId, 1);
            SotorLog.Info($"Red Wedding: the wedding is fixed at {s.Name} ({s.StringId}).");
            return s;
        }

        internal static Settlement PickSeat()
        {
            Hero bride = SotorBloodPath.Bride();
            Clan clan = bride?.Clan != null && bride.Clan.Kingdom?.RulingClan == bride.Clan ? bride.Clan : PickRealm()?.RulingClan;
            if (clan == null) return null;
            return clan.Settlements.Where(s => s != null && s.IsTown).OrderByDescending(s => s.Town.Prosperity).FirstOrDefault()
                   ?? clan.Settlements.FirstOrDefault(s => s != null && s.IsCastle) ?? clan.HomeSettlement;
        }

        private static void FreeTheRoyalFamily(Settlement seat)
        {
            try
            {
                Kingdom realm = seat?.OwnerClan?.Kingdom ?? PickRealm();
                Clan clan = realm?.RulingClan ?? seat?.OwnerClan;
                var captives = new List<Hero>();
                if (clan?.Heroes != null) captives.AddRange(clan.Heroes.Where(h => h != null && h.IsAlive && h.IsPrisoner));
                Hero bride = SotorBloodPath.Bride();
                if (bride != null && bride.IsAlive && bride.IsPrisoner && !captives.Contains(bride)) captives.Add(bride);
                foreach (Hero h in captives)
                {
                    try { EndCaptivityAction.ApplyByReleasedByChoice(h, Hero.MainHero); }
                    catch (Exception ex) { SotorLog.Warn($"Red Wedding: {h.Name} could not be freed ({ex.GetType().Name}): {ex.Message}"); }
                }
                if (captives.Count > 0)
                    SotorLog.Info($"Red Wedding: {captives.Count} of the royal house freed for the wedding ({string.Join(", ", captives.Select(h => $"{h.Name}{(h.IsPrisoner ? " STILL HELD" : "")}"))}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: the royal family could not be freed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static Mission Open(Settlement seat)
        {
            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Countess();
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(SceneId, Levels, false, DecalAtlasGroup.All);
            AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
            if (rec.PlayingInCampaignMode)
            {
                atmosphere.TimeInfo.TimeOfDay = 22f;
                rec.AtmosphereOnCampaign = atmosphere;
            }
            SotorLog.Info($"Red Wedding: opening {SceneId} for {seat?.Name?.ToString() ?? "no seat"}.");
            FreeTheRoyalFamily(seat);
            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new MissionConversationLogic(),
                new AgentHumanAILogic(),
                new SotorRedWedding(seat),
            }.ToArray(), true, true);
        }

        public SotorRedWedding(Settlement seat)
        {
            _seat = seat;
            Current = this;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { Mission.CanAgentRout_AdditionalCondition -= NoOneLeaves; } catch { }
            StopPanicSound();
            if (Current == this) Current = null;
        }

        private const string PanicSound = "event:/map/ambient/node/settlements/2d/village_raided";
        private SoundEvent _panicLoop;

        private void StartPanicSound()
        {
            if (_panicLoop != null) return;
            try
            {
                int id = SoundEvent.GetEventIdFromString(PanicSound);
                if (id < 0) { SotorLog.Warn($"Red Wedding: the sound {PanicSound} is not registered; no panic in the background."); return; }
                _panicLoop = SoundEvent.CreateEvent(id, Mission.Scene);
                _panicLoop.Play();
                SotorLog.Info("Red Wedding: the hall's panic plays in the background (native's raided-village ambience).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: the hall's panic failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StopPanicSound()
        {
            try { if (_panicLoop != null) { _panicLoop.Stop(); _panicLoop.Release(); } } catch { }
            _panicLoop = null;
        }

        private bool NoOneLeaves(Agent agent) => false;

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                _realm = _seat?.OwnerClan?.Kingdom ?? PickRealm();
                _clan = _realm?.RulingClan ?? _seat?.OwnerClan;
                _kingHero = _clan?.Leader;

                Mission.SetMissionMode(MissionMode.Battle, true);
                Mission.IsFriendlyMission = false;
                Mission.IsInventoryAccessible = false;
                Mission.CanAgentRout_AdditionalCondition += NoOneLeaves;
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                _ours = Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                Mission.PlayerTeam = _ours;
                _theirs = Mission.Teams.Add(BattleSideEnum.Defender, _clan?.Color ?? 0xFF808080u, _clan?.Color2 ?? 0xFF303030u, _clan?.Banner);
                AtPeace(true);
                ReadVowMarks();
                var seats = FindSeats(out var high, out var west, out var east);
                _freeSeats.AddRange(west.Skip(1));
                _freeSeats.AddRange(east.Skip(1));
                Shuffle(_freeSeats);
                SpawnClan(high);
                SpawnOurs(east, west);
                FillEmptySeats(high, west, east);
                FindDoors();
                StartBand();
                SpawnGuards();
                SpawnCrowd();

                Mission.SetMissionMode(MissionMode.StartUp, true);
                Phase = Beat.Feast;
                SotorLog.Info($"Red Wedding: {_clan?.Name?.ToString() ?? "NO CLAN"} of {_realm?.Name?.ToString() ?? "no realm"}: the king {(_king != null ? "at the high table" : "MISSING")}, "
                              + $"{_clanAgents.Count} of the clan seated, {_guests.Count} guests, {_guards.Count} guards; the bride {_brideHero?.Name?.ToString() ?? "MISSING"}; "
                              + $"yours: {_allies.Count} (the Elder {(_elder != null ? "in" : "MISSING")}, the Countess {(_countess != null ? "in" : "MISSING")}, Rowan {(_rowan != null ? "in" : "out")}); "
                              + $"{seats} seats found ({high.Count} high, {west.Count} west, {east.Count} east).");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Red Wedding: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void AtPeace(bool peace)
        {
            if (_ours == null || _theirs == null) return;
            _ours.SetIsEnemyOf(_theirs, !peace);
            _theirs.SetIsEnemyOf(_ours, !peace);
        }

        private int FindSeats(out List<StandingPoint> high, out List<StandingPoint> west, out List<StandingPoint> east)
        {
            high = new List<StandingPoint>();
            west = new List<StandingPoint>();
            east = new List<StandingPoint>();
            var picked = new List<StandingPoint>();
            foreach (Chair chair in Mission.MissionObjects.OfType<Chair>())
            {

                var seats = new Dictionary<int, StandingPoint>();
                int solo = -1000;
                foreach (StandingPoint p in chair.StandingPoints)
                {

                    try { p.SetIsDisabledForPlayersSynched(true); } catch { }
                    int group = p is SandBox.Objects.AnimationPoints.AnimationPoint ap && ap.GroupId >= 0 ? ap.GroupId : solo--;
                    if (!seats.TryGetValue(group, out StandingPoint had) || (!IsFront(had) && IsFront(p))) seats[group] = p;
                }
                foreach (StandingPoint p in seats.Values)
                {
                    MatrixFrame f = p.GameEntity.GetGlobalFrame();
                    Vec3 at = f.origin;
                    if (at.z > 2f || at.y < 19f || at.y > 36.5f) continue;
                    Vec2 face = f.rotation.f.AsVec2;

                    Vec2 toTable;
                    if (at.y > HighSeatsY) toTable = new Vec2(0f, -1f);
                    else
                    {
                        float axis = at.x < HallX ? 26.6f : 36.0f;
                        toTable = new Vec2(axis - at.x, 0f);
                    }
                    if (toTable.LengthSquared > 0.01f && Vec2.DotProduct(face, toTable.Normalized()) < 0.3f) continue;
                    if (picked.Any(q => q.GameEntity.GetGlobalFrame().origin.AsVec2.Distance(at.AsVec2) < 0.45f)) continue;
                    picked.Add(p);
                    if (at.y > HighSeatsY) high.Add(p);
                    else if (at.x < HallX) west.Add(p);
                    else east.Add(p);
                }
            }

            high.Sort((a, b) => Math.Abs(a.GameEntity.GetGlobalFrame().origin.x - HallX).CompareTo(Math.Abs(b.GameEntity.GetGlobalFrame().origin.x - HallX)));
            Comparison<StandingPoint> north = (a, b) => b.GameEntity.GetGlobalFrame().origin.y.CompareTo(a.GameEntity.GetGlobalFrame().origin.y);
            west.Sort(north);
            east.Sort(north);
            return picked.Count;
        }

        private static bool IsFront(StandingPoint p)
        {
            try { return p != null && (p.GameEntity.Name ?? "").Contains("front"); }
            catch { return false; }
        }

        private const float GuestAgeMin = 20f, GuestAgeMax = 50f;

        private static void GuestBody(AgentBuildData build, CharacterObject who, Equipment outfit)
        {

            if (who.Age > 75f) return;
            BodyProperties body = who.GetBodyProperties(outfit, MBRandom.RandomInt(100000));
            bool wench = who.Occupation == Occupation.TavernWench;
            float min = wench ? SotorGravemootMarket.YoungMin : GuestAgeMin, max = wench ? SotorGravemootMarket.YoungMax : GuestAgeMax;
            SotorGravemootMarket.WithBody(build, SotorGravemootMarket.MakeYoung(body, min + MBRandom.RandomFloat * (max - min)));
        }

        private Agent Spawn(CharacterObject who, Vec3 at, Vec2 face, Team team, bool civilian, Formation formation = null, bool vary = false)
        {
            if (who == null) return null;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(at + new Vec3(0f, 0f, 0.2f))
                .InitialDirection(face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward)
                .NoHorses(true)
                .CivilianEquipment(civilian)
                .Controller(AgentControllerType.AI);
            if (formation != null) build.Formation(formation);
            if (!who.IsHero)
            {
                Equipment outfit = vary ? RandomCivilian(who) : null;
                if (outfit != null) build.Equipment(outfit);
                GuestBody(build, who, outfit);
            }
            Agent a = Mission.SpawnAgent(build);
            if (a == null) return null;
            a.FadeIn();
            a.SetWatchState(Agent.WatchState.Patrolling);
            return a;
        }

        private Agent SpawnSeated(CharacterObject who, StandingPoint seat, Team team, bool civilian, bool vary = false)
        {
            if (seat == null) return null;
            MatrixFrame f = seat.GameEntity.GetGlobalFrame();
            Agent a = Spawn(who, f.origin, f.rotation.f.AsVec2, team, civilian, null, vary);
            if (a == null) return null;

            if (!who.IsHero) SotorMythicBaseMission.GiveBandActions(a, "_villager");
            Meal meal = PickMeal(who, team);
            SetHandItem(seat, meal == Meal.Eat ? Ham : meal == Meal.Drink ? DrinkingMug : "");
            TakeSeat(a, seat);
            _seated.Add((a, seat));
            if (meal != Meal.None)
                _diners.Add(new Diner { A = a, Seat = seat, Act = meal == Meal.Eat ? EatAct : DrinkAct, NextAt = Mission.CurrentTime + 3f + MBRandom.RandomFloat * 6f });
            NoTalk(a);
            return a;
        }

        private enum Meal { None, Eat, Drink }

        private sealed class Diner
        {
            public Agent A;
            public StandingPoint Seat;
            public ActionIndexCache Act;
            public float NextAt, StopAt;
            public bool Playing;
        }

        private const string Ham = "foods_cured_ham_leg", DrinkingMug = "kitchen_mug_a_drink_anim";
        private const float MealMin = 4f, MealMax = 9f, PauseMin = 2f, PauseMax = 7f;
        private static readonly ActionIndexCache EatAct = ActionIndexCache.Create("act_sit_eating_1");
        private static readonly ActionIndexCache DrinkAct = ActionIndexCache.Create("act_sit_and_drink_idle");
        private readonly List<Diner> _diners = new List<Diner>();
        private float _dineTick;

        private static readonly System.Reflection.FieldInfo SeatItemsField =
            AccessTools.Field(typeof(SandBox.Objects.AnimationPoints.AnimationPoint), "_itemsForBones");
        private static readonly System.Reflection.FieldInfo SeatRightField =
            AccessTools.Field(typeof(SandBox.Objects.AnimationPoints.AnimationPoint), "_selectedRightHandItem");
        private static readonly System.Reflection.FieldInfo SeatLeftField =
            AccessTools.Field(typeof(SandBox.Objects.AnimationPoints.AnimationPoint), "_selectedLeftHandItem");
        private static readonly System.Reflection.MethodInfo SeatActionCodes =
            AccessTools.Method(typeof(SandBox.Objects.AnimationPoints.AnimationPoint), "SetActionCodes");

        private Meal PickMeal(CharacterObject who, Team team)
        {
            if (team == _ours) return Meal.None;
            float r = MBRandom.RandomFloat;
            if (who.IsHero) return r < 0.6f ? Meal.Drink : Meal.None;
            return r < 0.45f ? Meal.Eat : r < 0.9f ? Meal.Drink : Meal.None;
        }

        private static void SetHandItem(StandingPoint seat, string right)
        {
            if (!(seat is SandBox.Objects.AnimationPoints.AnimationPoint ap)) return;
            try
            {
                (SeatItemsField?.GetValue(ap) as System.Collections.IList)?.Clear();
                SeatRightField?.SetValue(ap, "");
                SeatLeftField?.SetValue(ap, "");
                ap.RightHandItem = right ?? "";
                ap.LeftHandItem = "";
                if (ap is SandBox.Objects.AnimationPoints.ChairUsePoint c)
                {
                    c.Drink = false;
                    c.Eat = false;
                    c.NearTable = false;
                }
                SeatActionCodes?.Invoke(ap, null);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: a seat's hand item could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickDiners()
        {
            if (_diners.Count == 0 || Mission.CurrentTime < _dineTick) return;
            _dineTick = Mission.CurrentTime + 0.25f;
            bool talking = Talking;
            float now = Mission.CurrentTime;
            foreach (Diner d in _diners)
            {
                Agent a = d.A;
                try
                {
                    if (a == null || !a.IsActive() || a.CurrentlyUsedGameObject != d.Seat) { d.Playing = false; continue; }
                    if (!(d.Seat is SandBox.Objects.AnimationPoints.AnimationPoint ap) || !ap.IsArriveActionFinished) continue;
                    ActionIndexCache upper = a.GetCurrentAction(1);
                    if (d.Playing)
                    {
                        bool going = upper == d.Act;
                        if (going && now < d.StopAt && !talking) continue;
                        if (going) a.SetActionChannel(1, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.5f, 0f, false, -0.2f, 0, true);
                        d.Playing = false;
                        d.NextAt = now + MBRandom.RandomFloatRanged(PauseMin, PauseMax);
                        continue;
                    }
                    if (talking || now < d.NextAt || upper != ActionIndexCache.act_none) continue;
                    if (a.SetActionChannel(1, d.Act, false, 0UL, 0f, MBRandom.RandomFloatRanged(0.85f, 1.05f), -0.2f, 0.5f, MBRandom.RandomFloat * 0.3f, false, -0.2f, 0, true))
                    {
                        d.Playing = true;
                        d.StopAt = now + MBRandom.RandomFloatRanged(MealMin, MealMax);
                    }
                    else d.NextAt = now + PauseMax;
                }
                catch { d.Playing = false; d.NextAt = now + PauseMax; }
            }
        }

        private void StopDining()
        {
            foreach (Diner d in _diners)
                try { if (d.A != null && d.A.IsActive() && d.A.GetCurrentAction(1) == d.Act) d.A.SetActionChannel(1, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.3f, 0f, false, -0.2f, 0, true); } catch { }
            _diners.Clear();
        }

        private static void TakeSeat(Agent agent, StandingPoint seat)
        {
            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
            try { agent.UseGameObject(seat, -1); } catch (Exception ex) { SotorLog.Warn($"Red Wedding: {agent.Name} could not sit ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void NoTalk(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Add(a);
        }

        private void SpawnClan(List<StandingPoint> high)
        {

            var members = _clan?.Heroes?.Where(h => h != null && h.IsAlive && !h.IsChild && (!h.IsPrisoner || h == _kingHero) && h != Hero.MainHero && h.CharacterObject != null)
                .OrderBy(h => h == _kingHero ? 0 : h == _kingHero?.Spouse ? 1 : 2).ThenByDescending(h => h.Age).Take(MostClan).ToList() ?? new List<Hero>();

            Hero spouse = Hero.MainHero?.Spouse;
            Hero turned = SotorBloodPath.Bride();
            bool turnedFits = turned != null && turned.IsAlive && !turned.IsPrisoner && turned.CharacterObject != null;
            if (turnedFits && !members.Contains(turned)) members.Add(turned);
            _brideHero = turnedFits ? turned
                : spouse != null && spouse.Clan == _clan ? spouse
                : members.Where(h => h != _kingHero && h.IsFemale != Hero.MainHero.IsFemale && h.Spouse == null).OrderBy(h => h.Age).FirstOrDefault()
                  ?? members.Where(h => h != _kingHero).OrderBy(h => h.Age).FirstOrDefault();
            int hi = 0;
            foreach (Hero h in members)
            {
                if (h == _brideHero) continue;
                StandingPoint seat = h == _kingHero ? (hi < high.Count ? high[hi++] : null)
                    : hi < high.Count ? high[hi++] : NextFreeSeat();
                Agent a = seat != null ? SpawnSeated(h.CharacterObject, seat, _theirs, true)
                    : Spawn(h.CharacterObject, HallMiddle + new Vec3(-8f, -2f + _clanAgents.Count * 0.9f, 0f), Vec2.Forward, _theirs, true);
                if (a == null) continue;
                _clanAgents.Add(a);
                Talkable(a);
                if (h == _kingHero) _king = a;
                else
                {
                    if (_noble == null) _noble = a;
                    _theirLords.Add(a);
                }
            }

            if (_brideHero?.CharacterObject != null)
                _bride = Spawn(_brideHero.CharacterObject, BrideSpot, _brideFace.IsValid ? _brideFace : Vec2.Forward, _ours, true);
            CharacterObject priest = MBObjectManager.Instance.GetObject<CharacterObject>("sotor_wedding_priest")
                                     ?? MBObjectManager.Instance.GetObject<CharacterObject>("cutscene_monk") ?? Folk?.Townsman;
            _priest = Spawn(priest, PriestSpot, -Vec2.Forward, _theirs, true);
            if (_priest != null)
                try { _priest.SetAgentFlags(_priest.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
        }

        private void SpawnOurs(List<StandingPoint> east, List<StandingPoint> west)
        {

            Vec3 entrance = Ground(Vestibule + new Vec3(0f, 1.6f, 0f));
            _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                .Team(_ours).InitialPosition(entrance + new Vec3(0f, 0f, 0.2f)).InitialDirection(Vec2.Forward)
                .NoHorses(true).CivilianEquipment(true).Controller(AgentControllerType.Player));
            _player.FadeIn();

            Agent Seat(CharacterObject who, bool civilian, List<StandingPoint> head)
            {
                StandingPoint s = head != null && head.Count > 0 && !head[0].HasUser && !_seated.Any(x => x.seat == head[0]) ? head[0] : NextFreeSeat();
                Agent a = s != null ? SpawnSeated(who, s, _ours, civilian) : Spawn(who, HallMiddle + new Vec3(8f, -2f + _allies.Count * 0.9f, 0f), Vec2.Forward, _ours, civilian);
                if (a != null) { _allies.Add(a); Talkable(a); }
                return a;
            }
            _elder = Seat(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorDialogs.VampireId), false, east);
            _countess = Seat(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), false, west);
            if (SotorBloodKeep.RowanJoined && SotorBloodKeep.RowanHero?.CharacterObject != null)
            {
                SotorVampireHouse.FullHealth(SotorBloodKeep.RowanHero);
                _rowan = Seat(SotorBloodKeep.RowanHero.CharacterObject, false, null);
            }
            foreach (Hero lord in SotorBloodPath.TurnedLords().Where(h => h != null && h.IsAlive && !h.IsPrisoner && h.CharacterObject != null).Take(MostLords))
            {
                Agent a = Seat(lord.CharacterObject, true, null);
                if (a != null) _ourLords.Add(a);
            }

        }

        private static readonly Vec3[] DoorFrames =
        {
            new Vec3(20.7f, 14.3f, 0f), new Vec3(41.9f, 14.3f, 0f), new Vec3(20.7f, 35.5f, 0f), new Vec3(41.9f, 35.5f, 0f),
            new Vec3(16.6f, 15.3f, 0f), new Vec3(46.0f, 15.2f, 0f), new Vec3(16.6f, 34.5f, 0f), new Vec3(46.0f, 34.5f, 0f),
            new Vec3(14.1f, 21.3f, 0f), new Vec3(14.1f, 28.5f, 0f), new Vec3(48.6f, 21.4f, 0f), new Vec3(48.6f, 28.5f, 0f),
            new Vec3(11.1f, 24.9f, 0f), new Vec3(51.5f, 24.9f, 0f),
            new Vec3(15.0f, 18.2f, 10.2f), new Vec3(47.6f, 18.3f, 10.2f), new Vec3(11.1f, 24.9f, 10.2f),
        };
        private readonly List<Vec3> _floorDoors = new List<Vec3>(), _upperDoors = new List<Vec3>();
        private int _doorTurn;

        private void FindDoors()
        {
            PathFaceRecord hall = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref hall, Ground(HallMiddle), true);
            foreach (Vec3 frame in DoorFrames)
            {
                Vec2 away = frame.AsVec2 - HallMiddle.AsVec2;
                away = away.LengthSquared > 0.01f ? away.Normalized() : Vec2.Forward;
                foreach (float k in new[] { 2.0f, 1.4f, 0.8f, 0f, -0.8f, -1.4f })
                {
                    Vec3 p = Ground(frame + new Vec3(away.x * k, away.y * k, 0f));
                    if (Math.Abs(p.z - frame.z) > 0.6f || !OnNavMesh(p) || !Reaches(p, hall)) continue;
                    if ((frame.z > 5f ? _upperDoors : _floorDoors).Any(d => d.Distance(p) < 2f)) break;
                    (frame.z > 5f ? _upperDoors : _floorDoors).Add(p);
                    break;
                }
            }
            SotorLog.Info($"Red Wedding: {_floorDoors.Count} door(s) on the floor and {_upperDoors.Count} on the gallery for the waves and the Countess's knights.");
        }

        private bool Reaches(Vec3 p, PathFaceRecord hall)
        {
            if (!hall.IsValid()) return true;
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            if (!r.IsValid()) return false;
            try { return Mission.Scene.DoesPathExistBetweenFaces(r.FaceIndex, hall.FaceIndex, false); }
            catch { return true; }
        }

        private Vec3 DoorSpot(bool upper)
        {
            List<Vec3> doors = upper && _upperDoors.Count > 0 ? _upperDoors : _floorDoors;
            if (doors.Count == 0) return Ground(HallMiddle + new Vec3(0f, 12f, 0f));
            Vec3 door = doors[_doorTurn++ % doors.Count];
            var spots = SpotsNear(door, 3);
            return spots.Count > 0 ? spots[MBRandom.RandomInt(spots.Count)] : door;
        }

        private void SendRetinue()
        {
            Formation f = _ours.GetFormation(FormationClass.Infantry);
            int made = 0;
            _doorTurn += _floorDoors.Count / 2;
            foreach (var (id, count) in Retinue)
            {
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                for (int i = 0; i < count && troop != null; i++)
                {
                    Vec3 at = DoorSpot(false);
                    Agent a = Spawn(troop, at, (HallMiddle - at).AsVec2, _ours, false, f);
                    if (a == null) continue;
                    NoTalk(a);
                    a.SetWatchState(Agent.WatchState.Alarmed);
                    _allies.Add(a);
                    made++;
                }
            }
            f?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            SotorLog.Info($"Red Wedding: the Countess's {made} knights burst in through the doors.");
        }

        private const float BandRoom = 4.5f;

        private static Vec2 FaceIn(Vec3 at, Vec2 face)
        {
            Vec2 toHall = HallMiddle.AsVec2 - at.AsVec2;
            if (toHall.LengthSquared < 0.01f) return face;
            toHall = toHall.Normalized();
            if (face.LengthSquared < 0.01f) return toHall;
            face = face.Normalized();
            return face.x * toHall.x + face.y * toHall.y < 0f ? toHall : face;
        }

        private void SpawnGuards()
        {
            CultureObject culture = GuardCulture();
            var tree = Tree(culture);
            var best = BestTroops(culture);
            var melee = best.Where(c => !c.IsRanged).ToList();

            var ranged = best.Where(c => c.IsRanged).ToList();
            if (ranged.Count == 0) ranged = tree.Where(c => c.IsRanged && c.Tier >= 3).OrderByDescending(c => c.Tier).Take(3).ToList();
            if (melee.Count == 0) melee = best;
            Vec3? band = _servantBand?.Position;
            var entities = new List<GameEntity>();
            Mission.Scene.GetEntities(ref entities);
            var posts = new List<(Vec3, Vec2)>();
            var upper = new List<(Vec3, Vec2)>();
            var gallery = new List<(Vec3, Vec2)>();
            foreach (GameEntity e in entities)
            {
                if (e == null) continue;
                string[] names = SotorTownMassacre.MarkerNames(e);
                if (names.Length == 0) continue;
                MatrixFrame g = e.GetGlobalFrame();
                if (band != null && band.Value.Distance(g.origin) < BandRoom) continue;

                Vec2 face = FaceIn(g.origin, g.rotation.f.AsVec2);
                if (names.Contains("sp_guard") && g.origin.z < 2f && g.origin.y > 17f) posts.Add((g.origin, face));
                else if (names.Contains("sp_guard") && g.origin.z >= 2f && OnNavMesh(g.origin)) upper.Add((g.origin, face));

                else if (names.Contains("sp_defender_archer_lords_hall") && g.origin.z > 8f && g.origin.z <= BalconyZ) gallery.Add((g.origin, face));
            }

            Formation gf = null;
            int m = 0;
            int moved = 0, dropped = 0;
            Vec3? Post(Vec3 at)
            {
                Vec3? p = Placed(at);
                if (p == null) dropped++;
                else if (p.Value.AsVec2.Distance(at.AsVec2) > 0.2f) moved++;
                return p;
            }
            foreach (var (at, face) in posts.Take(MostGuards))
            {
                if (melee.Count == 0) break;
                Vec3? p = Post(at);
                if (p == null) continue;
                Agent a = Spawn(melee[m++ % melee.Count], p.Value, face, _theirs, false, gf);
                if (a != null) { _guards.Add(a); NoTalk(a); }
            }
            const int kg = 0;
            Formation rf = null;
            int r = 0;
            Shuffle(gallery);
            foreach (var (at, face) in gallery.Take(MostCrossbows))
            {
                if (ranged.Count == 0) break;
                Vec3? p = Post(at);
                if (p == null) continue;
                Agent a = Spawn(ranged[r++ % ranged.Count], p.Value, face, _theirs, false, rf);
                if (a != null) { _guards.Add(a); NoTalk(a); }
            }

            Shuffle(upper);
            upper.AddRange(gallery.Skip(ranged.Count > 0 ? MostCrossbows : 0));
            int up = 0;
            foreach (var (at, face) in upper.Take(MostUpper))
            {
                if (melee.Count == 0) break;
                Vec3? p = Post(at);
                if (p == null) continue;
                Agent a = Spawn(melee[m++ % melee.Count], p.Value, face, _theirs, false, gf);
                if (a != null) { _guards.Add(a); NoTalk(a); up++; }
            }
            if (moved + dropped > 0) SotorLog.Info($"Red Wedding: {moved} guard post(s) blocked by furniture moved to a clear spot nearby, {dropped} dropped.");

            var roster = tree.Where(c => c.Tier >= 3).ToList();
            foreach (CharacterObject c in new[] { culture?.MeleeMilitiaTroop, culture?.MeleeEliteMilitiaTroop, culture?.RangedMilitiaTroop, culture?.RangedEliteMilitiaTroop })
                if (c != null && !roster.Contains(c)) roster.Add(c);
            var waveMelee = roster.Where(c => !c.IsRanged).ToList();
            var waveRanged = roster.Where(c => c.IsRanged).ToList();
            _waveMelee = waveMelee.Count > 0 ? waveMelee : melee;
            _waveRanged = waveRanged.Count > 0 ? waveRanged : ranged;
            SotorLog.Info($"Red Wedding: the waves' guard: {_waveMelee.Count} melee kinds [{string.Join(", ", _waveMelee.Select(c => c.StringId))}], "
                          + $"{_waveRanged.Count} ranged [{string.Join(", ", _waveRanged.Select(c => c.StringId))}].");
            SotorLog.Info($"Red Wedding: the guard ({culture?.StringId ?? "no culture"}): {Math.Min(posts.Count, MostGuards)} on the floor posts, {kg} behind the king, {up} on the upper floors ({upper.Count} posts), "
                          + $"{(ranged.Count > 0 ? Math.Min(gallery.Count, MostCrossbows) : 0)} crossbows in the gallery; {Waves} waves of {WaveSize} through the doors, each when the last is nearly done.");
        }

        private List<CharacterObject> _waveMelee = new List<CharacterObject>(), _waveRanged = new List<CharacterObject>();

        private const int Dancers = 4, Servers = 4, GossipPairsFloor = 3, GossipPairsGallery = 2, AppleEaters = 6, Walkers = 4, GalleryWatchers = 4;

        private static readonly (Vec3 at, Vec2 toHall)[] FoodTables =
        {
            (new Vec3(20.9f, 31.0f, 0f), new Vec2(1f, 0f)), (new Vec3(41.8f, 31.0f, 0f), new Vec2(-1f, 0f)),
        };

        private static readonly Vec3 KitchenBoard = new Vec3(25.30f, 10.24f, 0f), KitchenOut = new Vec3(27.6f, 12.0f, 0f);
        private readonly List<(Agent agent, ActionIndexCache act)> _busy = new List<(Agent, ActionIndexCache)>();
        private readonly List<(Agent agent, sbyte bone, string prefab)> _held = new List<(Agent, sbyte, string)>();

        private const float GalleryZ = 10.2f, CryGap = 10f;
        private static readonly Vec3[] DancerSpots =
        {
            new Vec3(29.6f, 21.0f, 0.2f), new Vec3(33.0f, 22.6f, 0.2f), new Vec3(29.6f, 26.2f, 0.2f), new Vec3(33.0f, 27.8f, 0.2f),
        };
        private static readonly Vec3[][] ServerLoops =
        {

            new[] { new Vec3(27.6f, 12.0f, 0.2f), new Vec3(23.3f, 26.0f, 0.2f) },
            new[] { new Vec3(27.6f, 12.0f, 0.2f), new Vec3(39.3f, 26.0f, 0.2f) },
        };
        private readonly List<Agent> _crowd = new List<Agent>();
        private float _nextCry = -1f;

        private readonly MBList<Agent> _nearBuf = new MBList<Agent>();

        private Agent KillerNear(Vec3 at, float reach)
        {
            if (Phase != Beat.Fighting) return null;
            _nearBuf.Clear();
            Agent best = null;
            float bd = float.MaxValue;
            foreach (Agent o in Mission.GetNearbyAgents(at.AsVec2, reach, _nearBuf))
            {
                if (o == null || !o.IsActive() || !o.IsHuman || o.Team != _ours) continue;
                float d = o.Position.DistanceSquared(at);
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        private Agent SpawnCivilian(CharacterObject who, Vec3 at, Vec2 face, bool dancer = false)
        {
            if (who == null) return null;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(_theirs).InitialPosition(at + new Vec3(0f, 0f, 0.2f))
                .InitialDirection(face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward)
                .NoHorses(true).CivilianEquipment(true).Controller(AgentControllerType.AI);
            Equipment outfit = RandomCivilian(who);
            if (outfit != null) build.Equipment(outfit);

            if (dancer) SotorGravemootMarket.WithBody(build, SotorMythicBaseMission.DancerBody(who));
            else GuestBody(build, who, outfit);
            Agent a = Mission.SpawnAgent(build);
            if (a == null) return null;
            a.FadeIn();
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            Talkable(a);
            return a;
        }

        private List<Vec3> LevelPoints(bool gallery)
        {
            var list = new List<Vec3>();
            for (float x = 8f; x <= 56f; x += 2f)
                for (float y = 6f; y <= 44f; y += 2f)
                {
                    if (!gallery)
                    {
                        if (x < 17f || x > 46f || y < 17f || y > 33.5f) continue;
                        bool tables = y > 19f && y < 34f && ((x > 24.6f && x < 28.6f) || (x > 34f && x < 38f));
                        if (tables || new Vec2(x, y).Distance(Groom.AsVec2) < 3f) continue;
                    }
                    float z = gallery ? GalleryZ : 0.2f;
                    Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, new Vec3(x, y, z + 0.6f), false).GetGroundVec3();
                    if (!g.IsValid || Math.Abs(g.z - z) > 1.2f || !OnNavMesh(g) || !Clear(g)) continue;
                    list.Add(g);
                }
            return list;
        }

        private void SpawnCrowd()
        {
            CultureObject culture = Folk;
            CharacterObject man = culture?.Townsman, woman = culture?.Townswoman ?? man;
            if (woman == null) return;
            man = man ?? woman;

            CharacterObject dancerWho = culture?.FemaleDancer != null && culture.FemaleDancer.IsFemale ? culture.FemaleDancer : woman;
            CharacterObject serverWho = culture?.TavernWench != null && culture.TavernWench.IsFemale ? culture.TavernWench : woman;
            CharacterObject cookWho = culture?.Tavernkeeper ?? man;
            CharacterObject Folks() => MBRandom.RandomInt(2) == 0 ? man : woman;
            int dancers = 0, servers = 0, examiners = 0, gossips = 0, eaters = 0, walkers = 0, watchers = 0;
            bool cook = false;

            string dance = null;
            try { dance = MBObjectManager.Instance.GetObject<SandBox.Objects.InstrumentData>("dancing")?.StandingAction; } catch { }
            foreach (Vec3 s in DancerSpots.Take(Dancers))
            {
                Vec3 at = Ground(s);
                if (!OnNavMesh(at)) continue;
                Agent a = SpawnCivilian(dancerWho, at, new Vec2(HallX - at.x, 0f), true);
                if (a == null) continue;
                SotorMythicBaseMission.GiveBandActions(a, "_dancer");
                Calm(a, null);
                if (!string.IsNullOrEmpty(dance)) Busy(a, dance);
                _crowd.Add(a);
                _dancers.Add(a);
                dancers++;
            }

            for (int i = 0; i < Servers; i++)
            {
                Vec3[] loop = ServerLoops[i % ServerLoops.Length].Select(Ground).Where(p => OnNavMesh(p) && Clear(p)).ToArray();
                if (loop.Length < 2) continue;
                Vec3 at = loop[(i / ServerLoops.Length * 2) % loop.Length];
                Agent a = SpawnCivilian(serverWho, at, Vec2.Forward);
                if (a == null) continue;
                SotorMythicBaseMission.GiveBandActions(a, "_barmaid");
                Calm(a, loop);
                Hold(a, "kitchen_pitcher_b_tavern", false);
                _crowd.Add(a);
                _servers.Add(a);
                servers++;
            }

            Vec3? cookAt = null;
            for (int k = 0; k < 16 && cookAt == null; k++)
            {
                float ang = (float)(Math.PI * 2 * k / 16.0);
                foreach (float r in new[] { 0.65f, 0.8f, 0.95f })
                {
                    Vec3 p = Ground(KitchenBoard + new Vec3((float)Math.Cos(ang) * r, (float)Math.Sin(ang) * r, 0f));
                    if (Math.Abs(p.z - KitchenBoard.z) > 0.6f || !OnNavMesh(p) || !Clear(p)) continue;
                    cookAt = p;
                    break;
                }
            }
            if (cookAt != null)
            {
                Agent a = SpawnCivilian(cookWho, cookAt.Value, (KitchenBoard - cookAt.Value).AsVec2);
                if (a != null)
                {
                    SotorMythicBaseMission.GiveBandActions(a, "_villager");
                    Calm(a, null);
                    Busy(a, "act_bartender_bake", "tavernkeeper_knife");
                    _crowd.Add(a);
                    _servers.Add(a);
                    cook = true;
                }
            }

            var walkTo = new List<Vec3>();
            foreach (var (table, toHall) in FoodTables)
            {
                Vec2 along = new Vec2(toHall.y, -toHall.x);
                foreach (float off in new[] { -0.7f, 0.7f })
                {
                    Vec3 front = table + new Vec3(toHall.x * 1.05f + along.x * off, toHall.y * 1.05f + along.y * off, 0f);
                    Vec3? p = Placed(front);
                    if (p == null) continue;
                    Agent a = SpawnCivilian(Folks(), p.Value, -toHall);
                    if (a == null) continue;
                    SotorMythicBaseMission.GiveBandActions(a, "_villager");
                    Calm(a, null);
                    Busy(a, "act_citizen_stall");
                    _crowd.Add(a);
                    examiners++;
                }
                Vec3? w = Placed(table + new Vec3(toHall.x * 2.2f, toHall.y * 2.2f, 0f));
                if (w != null) walkTo.Add(w.Value);
            }
            Vec3? kitchenDoor = Placed(KitchenOut);
            if (kitchenDoor != null) walkTo.Add(kitchenDoor.Value);

            foreach (bool gallery in new[] { false, true })
            {
                List<Vec3> pts = LevelPoints(gallery);
                Shuffle(pts);
                int pairs = gallery ? GossipPairsGallery : GossipPairsFloor;
                foreach (Vec3 at in pts)
                {
                    if (pairs <= 0) break;
                    if (Crowded(at)) continue;
                    Vec3? mate = null;
                    for (int k = 0; k < 8 && mate == null; k++)
                    {
                        float ang = (float)(Math.PI * 2 * k / 8.0);
                        Vec3 p = Ground(at + new Vec3((float)Math.Cos(ang) * 1.1f, (float)Math.Sin(ang) * 1.1f, 0f));
                        if (Math.Abs(p.z - at.z) < 0.4f && OnNavMesh(p) && Clear(p) && !Crowded(p)) mate = p;
                    }
                    if (mate == null) continue;
                    Agent a = SpawnCivilian(Folks(), at, (mate.Value - at).AsVec2), b = SpawnCivilian(Folks(), mate.Value, (at - mate.Value).AsVec2);
                    foreach (Agent g in new[] { a, b })
                    {
                        if (g == null) continue;
                        SotorMythicBaseMission.GiveBandActions(g, "_villager");
                        Calm(g, null);
                        Busy(g, "act_gossip");
                        _crowd.Add(g);
                        gossips++;
                    }
                    pairs--;
                }
                foreach (Vec3 at in pts)
                {
                    if (gallery ? watchers >= GalleryWatchers : eaters >= AppleEaters && walkers >= Walkers) break;
                    if (Crowded(at)) continue;
                    Agent a = SpawnCivilian(Folks(), at, (HallMiddle - at).AsVec2);
                    if (a == null) continue;
                    SotorMythicBaseMission.GiveBandActions(a, "_villager");
                    _crowd.Add(a);
                    if (gallery) { Calm(a, null); watchers++; }
                    else if (eaters < AppleEaters) { Calm(a, null); Busy(a, "act_eating", "apple"); eaters++; }
                    else
                    {

                        Vec3[] lane = walkTo.Count >= 2 && kitchenDoor != null
                            ? new[] { kitchenDoor.Value, walkTo[walkers % (walkTo.Count - 1)] }
                            : new[] { at };
                        Calm(a, lane);
                        walkers++;
                    }
                }
            }
            SotorLog.Info($"Red Wedding: the crowd ({culture?.StringId}): {dancers} dancers ({dancerWho?.StringId}), {servers} serving girls with pitchers ({serverWho?.StringId}), "
                          + $"the cook {(cook ? $"at the chopping board ({cookWho?.StringId})" : "MISSING (no clear spot by the board)")}, {examiners} at the food tables, {gossips} gossiping, "
                          + $"{eaters} eating apples, {walkers} walking between the tables and the kitchen, {watchers} watching from the gallery.");
        }

        private bool Crowded(Vec3 p) => Mission.Agents.Any(o => o != null && o.IsActive() && o.Position.Distance(p) < 1f);

        private void Busy(Agent a, string action, string right = null, string left = null)
        {
            if (a == null) return;
            ActionIndexCache act;
            try { act = ActionIndexCache.Create(action); }
            catch { return; }
            _busy.Add((a, act));
            Hold(a, right, true);
            Hold(a, left, false);
            Loop(a, act, MBRandom.RandomFloat);
        }

        private static void Loop(Agent a, ActionIndexCache act, float progress)
        {
            if (a == null || !a.IsActive()) return;
            try { a.SetActionChannel(0, act, true, 0UL, 0f, 1f, -0.2f, 0.4f, progress, false, -0.2f, 0, true); } catch { }
        }

        private void Hold(Agent a, string prefab, bool right)
        {
            if (a == null || string.IsNullOrEmpty(prefab)) return;
            try
            {
                var nav = a.GetComponent<CampaignAgentComponent>()?.AgentNavigator;
                if (nav == null) return;
                sbyte bone = right ? a.Monster.MainHandItemBoneIndex : a.Monster.OffHandItemBoneIndex;
                nav.SetPrefabVisibility(bone, prefab, true);
                _held.Add((a, bone, prefab));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: {prefab} could not be put in a hand ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void DropEverything()
        {
            foreach (var (a, bone, prefab) in _held)
                try { a?.GetComponent<CampaignAgentComponent>()?.AgentNavigator?.SetPrefabVisibility(bone, prefab, false); } catch { }
            _held.Clear();
            _busy.Clear();
        }

        private void Rebusy()
        {
            bool talking = Talking;
            if (_wasTalking && !talking)
                foreach (var (a, act) in _busy) Loop(a, act, MBRandom.RandomFloat);
            _wasTalking = talking;
        }

        private void Calm(Agent a, Vec3[] wander)
        {
            SotorPanicBehavior p = SotorPanicBehavior.On(a);
            if (p == null) return;
            p.Killer = KillerNear;
            p.WanderPoints = wander;
        }

        private void FillEmptySeats(params List<StandingPoint>[] rows)
        {
            CultureObject culture = Folk;
            int n = 0;
            foreach (List<StandingPoint> row in rows)
                foreach (StandingPoint seat in row)
                {
                    if (seat == null || seat.HasUser || _seated.Any(x => x.seat == seat)) continue;
                    CharacterObject who = MBRandom.RandomInt(2) == 0 ? culture?.Townsman : culture?.Townswoman;
                    Agent a = SpawnSeated(who ?? culture?.Townsman ?? culture?.Townswoman, seat, _theirs, true, true);
                    n++;
                    if (a == null) continue;
                    try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                    Talkable(a);
                    _guests.Add(a);
                }
            SotorLog.Info($"Red Wedding: {n} empty seat(s) taken by wedding guests ({_guests.Count} guests in all).");
        }

        private void PanicTheCrowd()
        {
            StopDining();
            DropEverything();
            foreach (Agent a in _guests.Concat(_crowd).Concat(new[] { _priest }))
            {
                if (a == null || !a.IsActive()) continue;
                try { if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(false); } catch { }
                try { a.SetActionChannel(0, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
                if (_crowd.Contains(a)) SotorMythicBaseMission.GiveBandActions(a, "_warrior");
                SotorPanicBehavior p = SotorPanicBehavior.On(a);
                if (p == null) continue;
                p.Killer = KillerNear;
                p.WanderPoints = null;
                p.Panic();
            }
            _nextCry = Mission.CurrentTime + 1.5f;
            StartPanicSound();
        }

        private readonly List<string> _criesLeft = new List<string>
            { "sotor_vp_s11_the_elders_way_4", "sotor_vp_s11_the_elders_way_5", "sotor_vp_s11_the_elders_way_6" };

        private void TickCries()
        {
            if (_nextCry < 0f || Mission.CurrentTime < _nextCry) return;
            _nextCry = Mission.CurrentTime + CryGap + MBRandom.RandomFloat * 4f;
            var running = _guests.Concat(_crowd).Where(a => a != null && a.IsActive()).ToList();
            if (running.Count == 0 || _criesLeft.Count == 0) { _nextCry = -1f; return; }
            int k = MBRandom.RandomInt(_criesLeft.Count);
            Bark(running[MBRandom.RandomInt(running.Count)], _criesLeft[k]);
            _criesLeft.RemoveAt(k);
        }

        private void SendWave()
        {
            _wavesSent++;
            Formation gf = _theirs.GetFormation(FormationClass.Infantry), rf = _theirs.GetFormation(FormationClass.Ranged);
            int made = 0;
            for (int i = 0; i < WaveSize; i++)
            {
                bool ranged = i % 3 == 2 && _waveRanged.Count > 0;
                List<CharacterObject> pool = ranged ? _waveRanged : _waveMelee;
                if (pool.Count == 0) continue;

                Vec3 at = DoorSpot(ranged || i % 4 == 3);
                Agent a = Spawn(pool[MBRandom.RandomInt(pool.Count)], at, (HallMiddle - at).AsVec2, _theirs, false, ranged ? rf : gf);
                if (a == null) continue;
                NoTalk(a);
                a.SetWatchState(Agent.WatchState.Alarmed);
                _guards.Add(a);
                made++;
                if (made == 1) try { a.MakeVoice(SkinVoiceManager.VoiceType.Yell, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction); } catch { }
            }
            gf?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            rf?.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);

            if (made > 0) try { SotorSound.Play2D(DoorSound, DoorSound + ".ogg", "SOTOR_Mythic"); } catch { }
            SotorLog.Info($"Red Wedding: wave {_wavesSent} through the doors: {made} more of the guard ({Mission.CurrentTime - _fightStartAt:0} s into the fight).");
        }

        private static List<CharacterObject> Tree(CultureObject culture)
        {
            var all = new List<CharacterObject>();
            void Walk(CharacterObject c, int depth)
            {
                if (c == null || depth > 8 || all.Contains(c)) return;
                all.Add(c);
                foreach (CharacterObject u in c.UpgradeTargets ?? new CharacterObject[0]) Walk(u, depth + 1);
            }
            Walk(culture?.EliteBasicTroop, 0);
            Walk(culture?.BasicTroop, 0);
            return all;
        }

        private static List<CharacterObject> BestTroops(CultureObject culture)
        {
            var all = Tree(culture);
            var top = all.Where(c => c.Tier >= 5).ToList();
            if (top.Count == 0) top = all.Where(c => c.Tier >= 4).ToList();
            if (top.Count == 0) top = all;
            return top;
        }

        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = MBRandom.RandomInt(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private Vec3 Ground(Vec3 p)
        {
            Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 0.5f), false).GetGroundVec3();
            return g.IsValid && Math.Abs(g.z - p.z) < 1.5f ? g : p;
        }

        private bool OnNavMesh(Vec3 p)
        {
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            return r.IsValid();
        }

        private List<Vec3> SpotsNear(Vec3 center, int count, float step = 1.2f)
        {
            var list = new List<Vec3>();
            for (int ring = 0; ring <= 10 && list.Count < count; ring++)
                for (int j = -ring; j <= ring && list.Count < count; j++)
                    for (int i = -ring; i <= ring && list.Count < count; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                        Vec3 g = Ground(center + new Vec3(i * step, j * step, 0f));
                        if (OnNavMesh(g) && Clear(g)) list.Add(g);
                    }
            return list;
        }

        private bool Clear(Vec3 g)
        {
            float top = g.z + 1.6f;
            foreach (var (dx, dy) in new[] { (0f, 0f), (0.3f, 0f), (-0.3f, 0f), (0f, 0.3f), (0f, -0.3f) })
            {
                try
                {
                    if (Mission.Scene.RayCastForClosestEntityOrTerrain(new Vec3(g.x + dx, g.y + dy, top), new Vec3(g.x + dx, g.y + dy, g.z - 0.3f), out float dist, 0.05f)
                        && top - dist > g.z + BandClear)
                        return false;
                }
                catch { }
            }
            return true;
        }

        private const float RiseSeconds = 1.5f, RiseReach = 1.5f;
        private readonly List<Agent> _risers = new List<Agent>();
        private float _risersAt = -1f;

        private void FreeTheRisers()
        {
            int moved = 0, stuck = 0;
            foreach (Agent a in _risers)
            {
                try
                {
                    if (a == null || !a.IsActive() || OnNavMesh(a.Position)) continue;
                    Vec3? to = NearestWalkable(a.Position, RiseReach);
                    if (to == null) { stuck++; continue; }
                    a.TeleportToPosition(to.Value);
                    moved++;
                }
                catch { }
            }
            _risers.Clear();
            SotorLog.Info($"Red Wedding: up from the high table: {moved} set onto the walkable lanes{(stuck > 0 ? $", {stuck} with none within {RiseReach:0.0} m" : "")}.");
        }

        private Vec3? NearestWalkable(Vec3 from, float reach)
        {
            const float step = 0.1f;
            int rings = (int)(reach / step);
            for (int ring = 1; ring <= rings; ring++)
            {
                Vec3? best = null;
                float bestD = float.MaxValue;
                for (int j = -ring; j <= ring; j++)
                    for (int i = -ring; i <= ring; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                        Vec3 g = Ground(from + new Vec3(i * step, j * step, 0f));
                        if (!OnNavMesh(g)) continue;
                        float d = g.AsVec2.DistanceSquared(from.AsVec2);
                        if (d < bestD) { bestD = d; best = g; }
                    }
                if (best != null) return best;
            }
            return null;
        }

        private Vec3? Placed(Vec3 post)
        {
            Vec3 g = Ground(post);
            if (OnNavMesh(g) && Clear(g)) return g;
            foreach (Vec3 p in SpotsNear(post, 8, 0.6f))
                if (p.AsVec2.Distance(post.AsVec2) < 2.5f) return p;
            return null;
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                TickFlight(dt);
                if (_fade != 0) TickFade(dt);
                _elderFury?.Tick(Mission);
                TickBand();
                foreach (Agent a in _stepOut) StepOut(a);
                _stepOut.Clear();
                switch (Phase)
                {
                    case Beat.Feast:
                        KeepSeated(dt);
                        Rebusy();
                        TickDiners();

                        GreetAtHighTable();

                        if (_vowsAsked && !Talking) StartVows();
                        return;
                    case Beat.Vows:
                        KeepSeated(dt);
                        TickDiners();

                        if (!_vowsTalked)
                        {
                            if (_timer < 0.5f) return;
                            _vowsTalked = true;
                            _timer = 0f;
                            Talk(_priest ?? _king, "the wedding");
                            return;
                        }

                        if (!Talking && _timer > 4f)
                        {
                            if (_treacheryAt < 0f) _treacheryAt = Mission.CurrentTime + TreacheryGap;
                            else if (Mission.CurrentTime >= _treacheryAt) SpringTheTrap();
                        }
                        return;
                    case Beat.Fighting:
                        TickFight();
                        return;
                    case Beat.Silent:
                        if (_timer < 2.5f || Talking || _reckoningStaged) return;

                        _reckoningStaged = true;
                        FadeThrough(StageTheReckoning, BeginTheReckoning);
                        return;
                    case Beat.AfterTalk:
                        if (Talking) return;
                        Finish();
                        return;
                    case Beat.Leaving:
                        if (_timer < 0.6f || Talking || _fleeing) return;
                        Phase = Beat.None;
                        Mission.EndMission();
                        return;
                    case Beat.Lost:
                        if (_timer < 3f) return;
                        Phase = Beat.None;
                        Mission.EndMission();
                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StartVows()
        {
            _vowsAsked = false;
            _vowsTalked = false;
            _treacheryAt = -1f;
            Phase = Beat.Vows;
            _timer = 0f;
            _servantBand?.Hush();
            NoMoreTalk();
            try
            {
                Vec3 face = PriestSpot - Groom;
                face.z = 0f;

                if (_player != null && _player.IsActive())
                {
                    _player.TeleportToPosition(Ground(Groom));
                    _player.LookDirection = _groomFace.IsValid ? _groomFace.ToVec3() : face.NormalizedCopy();
                }
                if (_bride != null && _bride.IsActive() && _bride.Position.Distance(BrideSpot) > 0.8f)
                {
                    _bride.TeleportToPosition(Ground(BrideSpot));
                    _bride.LookDirection = _brideFace.IsValid ? _brideFace.ToVec3() : face.NormalizedCopy();
                }

                if (_priest != null && _priest.IsActive())
                {
                    if (_priest.Position.Distance(PriestSpot) > 0.8f) _priest.TeleportToPosition(Ground(PriestSpot));
                    Vec3 couple = (Groom + BrideSpot) * 0.5f - _priest.Position;
                    couple.z = 0f;
                    _priest.LookDirection = couple.LengthSquared > 0.01f ? couple.NormalizedCopy() : -face.NormalizedCopy();
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: taking your place failed ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info("Red Wedding: \"Let us begin.\": the band falls silent, you take your place at the altar.");
        }

        private void NoMoreTalk()
        {
            foreach (Agent a in _ourLords.Concat(_theirLords).Concat(_guests).Concat(_crowd).Concat(_clanAgents).Concat(_allies)
                         .Concat(new[] { _king, _bride, _elder, _countess, _rowan, _priest }))
                NoTalk(a);
        }

        private void KeepSeated(float dt)
        {
            _seatCheck += dt;
            if (_seatCheck < 1.5f || Talking) return;
            _seatCheck = 0f;
            foreach (var (agent, seat) in _seated)
                if (agent != null && agent.IsActive() && agent.CurrentlyUsedGameObject != seat && !seat.HasUser) TakeSeat(agent, seat);
        }

        private void Talk(Agent with, string what)
        {
            try
            {
                if (with == null || !with.IsActive()) { SotorLog.Warn($"Red Wedding: no one to begin {what}."); return; }
                var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                if (talk != null) Uninteractable(talk).Remove(with);
                talk?.StartConversation(with, false);
                SotorLog.Info($"Red Wedding: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const float BandMin = 50f, BandMax = 180f, BandEar = 3f, BandHeard = 120f;

        private SotorServantBand _servantBand;

        private const float BalconyZ = 11f;

        private static readonly (Vec3 at, float floorZ, float spread)[] BandCandidates =
        {

            (new Vec3(31.3f, 17.3f, 11.8f), 11.8f, 1.0f), (new Vec3(31.3f, 17.5f, 11.8f), 11.8f, 1.0f), (new Vec3(31.3f, 17.6f, 11.8f), 11.8f, 0.9f),
            (new Vec3(35.6f, 15.6f, 10.2f), 10.2f, SotorServantBand.NativeSpread), (new Vec3(26.8f, 15.6f, 10.2f), 10.2f, SotorServantBand.NativeSpread),
            (new Vec3(38.6f, 15.6f, 10.2f), 10.2f, SotorServantBand.NativeSpread),
            (new Vec3(35.4f, 16.4f, 0f), 0f, SotorServantBand.NativeSpread), (new Vec3(28.0f, 16.0f, 0f), 0f, SotorServantBand.NativeSpread),
        };
        private const float BandClear = 0.3f;
        private float _bandSpread = SotorServantBand.NativeSpread;

        private Vec3? BandSpot(out Vec2 face, out bool upstairs)
        {
            face = Vec2.Forward;
            upstairs = false;
            Vec2 f = Vec2.Forward, s = new Vec2(f.y, -f.x);
            foreach (var (at, floorZ, spread) in BandCandidates)
            {
                string why = null;
                foreach (var (dx, dy) in new[] { (-spread, 1.0f), (spread, 1.0f), (-spread, 0.5f), (spread, 0.5f), (0f, 0f) })
                {
                    var p = new Vec3(at.x + s.x * dx + f.x * dy, at.y + s.y * dx + f.y * dy, floorZ);
                    Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, new Vec3(p.x, p.y, floorZ + 0.6f), false).GetGroundVec3();
                    if (!g.IsValid || Math.Abs(g.z - floorZ) > 0.35f) { why = $"ground at ({p.x:0.0}, {p.y:0.0}) is {(g.IsValid ? g.z.ToString("0.0") : "none")}"; break; }
                    if (!OnNavMesh(g)) { why = $"({p.x:0.0}, {p.y:0.0}) is off the walkable ground"; break; }
                    if (!Clear(g)) { why = $"something stands at ({p.x:0.0}, {p.y:0.0})"; break; }
                }
                if (why == null)
                {
                    upstairs = floorZ > 5f;
                    _bandSpread = spread;
                    return new Vec3(at.x, at.y, floorZ);
                }
                SotorLog.Info($"Red Wedding: the band does not fit at ({at.x:0.0}, {at.y:0.0}, {floorZ:0.0}): {why}.");
            }
            return null;
        }

        private void StartBand()
        {
            try
            {
                Vec3? at = BandSpot(out Vec2 bandFace, out bool upstairs);
                if (at == null) { SotorLog.Warn("Red Wedding: no clear spot for the band; no band."); return; }
                _servantBand = SotorServantBand.Start(Mission, at.Value, bandFace, SotorServantBand.Pyre, "Red Wedding", _bandSpread);
                if (_servantBand == null) return;
                _servantBand.FollowEar = true;

                _servantBand.StayPut = true;
                _servantBand.MinHeard = BandMin;
                _servantBand.MaxHeard = BandMax;
                _servantBand.Ear = BandEar;
                _servantBand.Heard = BandHeard;
                SotorLog.Info($"Red Wedding: the band {(at.Value.z > 11f ? "on the podium over the entrance" : upstairs ? "in the gallery over the entrance (the podium did not fit)" : "on the floor by the entrance (no gallery spot fit)")}, facing the high table, chairs {_bandSpread:0.00} m either side.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: the band failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickBand() => _servantBand?.Tick();

        private void SpringTheTrap()
        {
            if (Phase != Beat.Vows) return;
            Phase = Beat.Fighting;
            _timer = 0f;
            _servantBand?.Play(SotorServantBand.Feast);
            SotorBloodPathFlow.Banner("sotor_vp2_rw_doors");

            foreach (var (agent, seat) in _seated)
                if (agent != null && agent.IsActive() && agent.CurrentlyUsedGameObject != null) try { agent.StopUsingGameObject(false); } catch { }

            _risers.Clear();
            foreach (var (agent, seat) in _seated)
                try { if (agent != null && seat != null && seat.GameEntity.GetGlobalFrame().origin.y > HighSeatsY) _risers.Add(agent); } catch { }
            _risersAt = Mission.CurrentTime + RiseSeconds;
            _seated.Clear();
            Mission.IsFriendlyMission = false;
            AtPeace(false);

            _battlePending = true;

            foreach (Agent a in _clanAgents.Concat(_allies).Concat(new[] { _player, _bride }))
                if (a != null && a.IsActive() && a.IsHero) ArmFromWarGear(a);
            Formation theirs = _theirs.GetFormation(FormationClass.Infantry);
            foreach (Agent a in _clanAgents)
                if (a != null && a.IsActive()) try { a.Formation = theirs; a.SetWatchState(Agent.WatchState.Alarmed); } catch { }

            Formation theirRanged = _theirs.GetFormation(FormationClass.Ranged);
            foreach (Agent a in _guards)
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    bool ranged = (a.Character as CharacterObject)?.IsRanged == true;
                    if (a.Formation == null) a.Formation = ranged ? theirRanged : theirs;
                    a.SetWatchState(Agent.WatchState.Alarmed);
                }
                catch { }
            }
            theirs?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            _theirs.GetFormation(FormationClass.Ranged)?.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
            Formation ours = _ours.GetFormation(FormationClass.Infantry);
            foreach (Agent a in _allies.Concat(new[] { _bride }))
                if (a != null && a.IsActive()) try { a.Formation = ours; a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            ours?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            _player?.SetWatchState(Agent.WatchState.Alarmed);

            PanicTheCrowd();

            NoMoreTalk();
            if (_countess != null) SotorBloodKeepMission.ArmCountess(_countess);
            if (_elder != null) _elderFury = SotorElderFury.Empower(_elder, "the Red Wedding");
            Bark(_king, "sotor_vp_s10_in_the_hall_1");
            _elderShoutAt = Mission.CurrentTime + ElderShoutAfter;
            _barkAt = Mission.CurrentTime + NobleCryAfter;
            _nextWaveAt = Mission.CurrentTime + FirstWave;
            _fightStartAt = Mission.CurrentTime;
            SotorLog.Info($"Red Wedding: \"Now.\" {_clanAgents.Count(a => a.IsActive())} of the clan and {_guards.Count(a => a.IsActive())} guards against {_allies.Count(a => a.IsActive())} of yours.");
        }

        private static void ArmFromWarGear(Agent a)
        {
            try
            {
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                    if (!a.Equipment[i].IsEmpty) return;
                Equipment war = (a.Character as CharacterObject)?.FirstBattleEquipment;
                if (war == null) return;
                int put = 0;
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                {
                    EquipmentElement el = war[i];
                    if (el.IsEmpty || el.Item?.PrimaryWeapon == null || el.Item.PrimaryWeapon.IsRangedWeapon) continue;
                    var mw = new MissionWeapon(el.Item, el.ItemModifier, null);
                    a.EquipWeaponWithNewEntity(i, ref mw);
                    put++;
                }
                if (put > 0) a.TryToWieldWeaponInSlot(EquipmentIndex.WeaponItemBeginSlot, Agent.WeaponWieldActionType.Instant, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: {a.Name}'s blade failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Bark(Agent who, string id)
        {
            if (who == null || !who.IsActive()) return;
            try
            {
                TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, 2800, who.Character);

                CampaignBehaviors.SotorVoiceActingCompat.Speak(null, who.Character as CharacterObject, line.ToString());
            }
            catch { }
        }

        private bool _battlePending;

        private void TickFight()
        {
            if (_battlePending && !Talking)
            {
                _battlePending = false;
                try { Mission.SetMissionMode(MissionMode.Battle, false); } catch { }
                try { SoundEvent.PlaySound2D("event:/alerts/horns/attack"); } catch { }
                SendRetinue();
                SotorLog.Info("Red Wedding: the horn; the slaughter begins.");
            }
            TickCries();
            TickRecoveries();
            if (_risersAt > 0f && Mission.CurrentTime > _risersAt) { _risersAt = -1f; FreeTheRisers(); }

            if (_elderShoutAt > 0f && Mission.CurrentTime > _elderShoutAt)
            {
                _elderShoutAt = -1f;
                Bark(_elder, "sotor_vp_s10_the_wedding_8");
            }

            if (_barkAt > 0f && Mission.CurrentTime > _barkAt)
            {
                _barkAt = -1f;
                Agent n = _clanAgents.FirstOrDefault(a => a != null && a.IsActive() && a != _king);
                Bark(n, MBRandom.RandomInt(2) == 0 ? "sotor_vp_s10_in_the_hall_2" : "sotor_vp_s10_in_the_hall_3");
            }

            if (!_wavesDone && _nextWaveAt > 0f && Mission.CurrentTime >= _nextWaveAt)
            {
                float now = Mission.CurrentTime;
                int standing = _clanAgents.Concat(_guards).Count(a => a != null && a.IsActive());
                bool due = _wavesSent == 0
                           || (now - _lastWaveAt >= MinWaveGap && (standing <= NextWhenLeft || now - _lastWaveAt >= MaxWaveGap));
                if (due)
                {
                    SendWave();
                    _lastWaveAt = now;
                    if (_wavesSent >= Waves)
                    {
                        _wavesDone = true;
                        SotorLog.Info($"Red Wedding: the last wave is in ({_wavesSent} waves, {now - _fightStartAt:0} s into the fight).");
                    }
                }
            }
            TickStragglers();
            bool theirsLeft = !_wavesDone || _clanAgents.Concat(_guards).Any(a => a != null && a.IsActive());
            bool oursLeft = _allies.Any(a => a != null && a.IsActive() && !_downed.Contains(a)) || (_player != null && _player.IsActive() && !_downed.Contains(_player));
            if (!theirsLeft) Silence();
            else if (!oursLeft) Lose();
        }

        private const float StallCallIn = 20f, StallFlee = 25f;
        private float _theirLastHurt = -1f;
        private bool _calledIn;

        private bool IsTheirs(Agent a) => a != null && (_guards.Contains(a) || _clanAgents.Contains(a));

        private void TickStragglers()
        {
            if (!_wavesDone) return;
            if (_theirLastHurt < 0f) _theirLastHurt = Mission.CurrentTime;
            float quiet = Mission.CurrentTime - _theirLastHurt;
            if (quiet < (_calledIn ? StallFlee : StallCallIn)) return;
            var left = _clanAgents.Concat(_guards).Where(a => a != null && a.IsActive()).Distinct().ToList();
            if (left.Count == 0) return;
            _theirLastHurt = Mission.CurrentTime;
            if (!_calledIn)
            {
                _calledIn = true;
                Vec3 you = _player != null && _player.IsActive() ? _player.Position : HallMiddle;
                PathFaceRecord yours = PathFaceRecord.NullFaceRecord;
                try { Mission.Scene.GetNavMeshFaceIndex(ref yours, you, true); } catch { }
                int moved = 0;
                foreach (Agent a in left)
                {
                    float d = a.Position.Distance(you);
                    bool reach = Reaches(a.Position, yours);
                    SotorLog.Info($"Red Wedding: still standing after the last wave: {a.Name} at ({a.Position.x:0.0}, {a.Position.y:0.0}, "
                                  + $"{a.Position.z:0.0}), {d:0} m from you, {(reach ? "reachable" : "OUT OF REACH")}.");
                    if (reach && a.Position.z < GalleryZ - 1f && d < 25f) continue;
                    try
                    {
                        if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(false);
                        a.TeleportToPosition(DoorSpot(false));
                        a.SetWatchState(Agent.WatchState.Alarmed);
                        moved++;
                    }
                    catch { }
                }
                _theirs.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderCharge);
                _theirs.GetFormation(FormationClass.Ranged)?.SetMovementOrder(MovementOrder.MovementOrderCharge);
                SotorLog.Info($"Red Wedding: {left.Count} of theirs left and nobody has struck one for {StallCallIn:0} s; {moved} come in through a floor door.");
                return;
            }
            foreach (Agent a in left) try { a.FadeOut(true, false); } catch { }
            SotorLog.Info($"Red Wedding: {left.Count} of theirs still out of the fight {StallFlee:0} s later; they flee the hall.");
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (affectedAgent == null || Phase != Beat.Fighting) return;
            if (IsTheirs(affectedAgent)) _theirLastHurt = Mission.CurrentTime;

            if (affectedAgent == _player) return;

            if (affectedAgent == _countess && SotorCountessMist.Handled(affectedAgent)) return;
            if (affectedAgent == _elder || affectedAgent == _countess || affectedAgent == _rowan)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                if (affectedAgent.Health <= 1.5f && !_downed.Contains(affectedAgent)) _stepOut.Add(affectedAgent);
                return;
            }
        }

        private void StepOut(Agent a)
        {
            if (a == null || !_downed.Add(a)) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Invulnerable);
                if (a != _player)
                {
                    a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                    _downedAt[a] = Mission.CurrentTime;

                    HoldStill(a);
                    SotorKnockDown.Fall(a);
                }
                SotorLog.Info($"Red Wedding: {a.Name} is {(a == _player ? "beaten down and steps out of the fight" : "knocked down")}.");
            }
            catch { }
        }

        private const float RecoverAfter = 12f, RecoverHealth = 0.5f;
        private readonly Dictionary<Agent, float> _downedAt = new Dictionary<Agent, float>();

        private void ReleaseHurt()
        {
            foreach (Agent a in _downedAt.Keys.ToList())
            {
                if (a == null || !a.IsActive()) continue;
                try { a.DisableScriptedMovement(); } catch { }
                try { a.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
            }
        }

        private void HoldStill(Agent a)
        {
            try
            {
                var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, a.Position, false);
                a.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack);
            }
            catch { }
        }

        private static ActionIndexCache _wearyStart, _wearyLoop;
        private static bool _wearyMade;

        private static void PlayWeary(Agent agent, bool start)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {

                if (!_wearyMade) { _wearyStart = ActionIndexCache.Create("act_conversation_weary_start"); _wearyLoop = ActionIndexCache.Create("act_conversation_weary_loop"); _wearyMade = true; }
                ActionIndexCache now = agent.GetCurrentAction(0);
                if (!start && (now == _wearyStart || now == _wearyLoop)) return;
                agent.SetActionChannel(0, start ? _wearyStart : _wearyLoop, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch { }
        }

        private void TickRecoveries()
        {
            if (_downedAt.Count == 0) return;
            foreach (var kv in _downedAt.ToList())
            {
                Agent a = kv.Key;
                if (a == null || !a.IsActive()) { _downedAt.Remove(a); continue; }
                if (Mission.CurrentTime - kv.Value < RecoverAfter) { SotorKnockDown.Tick(a, Mission.CurrentTime - kv.Value, RecoverAfter); continue; }
                _downedAt.Remove(a);
                _downed.Remove(a);
                SotorKnockDown.Up(a);
                try
                {
                    try { a.DisableScriptedMovement(); } catch { }
                    try { a.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
                    a.Health = Math.Max(a.Health, a.HealthLimit * RecoverHealth);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    Formation ours = _ours.GetFormation(FormationClass.Infantry);
                    if (ours != null && a.Formation != ours) a.Formation = ours;
                    a.SetWatchState(Agent.WatchState.Alarmed);
                    SotorLog.Info($"Red Wedding: {a.Name} rises again and rejoins the fight.");
                }
                catch { }
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
            if (affectedAgent == null) return;

            if (affectedAgent == _player && Phase == Beat.Fighting)
            {
                SotorLog.Info($"Red Wedding: you fall ({agentState}).");
                Lose();
                return;
            }
            if (Phase == Beat.Fighting && IsTheirs(affectedAgent)) _theirLastHurt = Mission.CurrentTime;
            if (_clanAgents.Contains(affectedAgent) && affectedAgent.Character is CharacterObject c && c.HeroObject != null) _slain.Add(c.HeroObject);
        }

        private void Kill(Agent a)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Mortal);
                var blow = new Blow(_bride != null && _bride.IsActive() ? _bride.Index : a.Index)
                {
                    DamageType = DamageTypes.Cut,
                    BaseMagnitude = 10000f,
                    GlobalPosition = a.Position,
                    DamagedPercentage = 1f,
                };
                a.Die(blow, Agent.KillInfo.Invalid);
            }
            catch
            {
                try { a.FadeOut(true, false); } catch { }
            }
        }

        private void Silence()
        {
            Phase = Beat.Silent;
            _timer = 0f;
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            AtPeace(true);
            foreach (Agent a in _guests.Concat(_crowd).Concat(new[] { _priest })) if (a != null && a.IsActive()) try { a.FadeOut(true, false); } catch { }
            _nextCry = -1f;
            StopPanicSound();
            foreach (Agent a in _allies.Concat(new[] { _player, _bride }))
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    a.SetWatchState(Agent.WatchState.Patrolling);
                    if (_downed.Contains(a)) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    if (a == _elder || a == _countess || a == _rowan) a.Health = a.HealthLimit;
                }
                catch { }
            }
            _downed.Clear();
            ReleaseHurt();
            _downedAt.Clear();
            _ours.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);

            if (_player != null)
            {
                WalkTo(_countess, _player.Position + new Vec3(1.3f, 1.0f, 0f));
                WalkTo(_elder, _player.Position + new Vec3(-1.3f, 1.0f, 0f));
                WalkTo(_rowan, _player.Position + new Vec3(0f, -1.6f, 0f));
            }
            SotorLog.Info($"Red Wedding: the hall is silent; {_slain.Count} of the clan slain.");
        }

        private static readonly Vec3 ReckonPlayer = new Vec3(31.3f, 29.6f, 0.2f);
        private static readonly Vec3 ReckonCountess = new Vec3(30.0f, 32.0f, 0.2f);
        private static readonly Vec3 ReckonElder = new Vec3(32.6f, 32.0f, 0.2f);
        private static readonly Vec3 ReckonRowan = new Vec3(32.9f, 29.2f, 0.2f);
        private bool _reckoningStaged;

        private void StageTheReckoning()
        {
            int gone = 0;
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || a == _player || a == _elder || a == _countess || a == _rowan) continue;
                if (_servantBand != null && _servantBand.Has(a)) continue;
                if (a.IsMount && (a.RiderAgent == null || a.RiderAgent == _player)) continue;
                try { a.FadeOut(true, false); gone++; } catch { }
            }
            _stepOut.Clear();
            _downed.Clear();
            ReleaseHurt();
            _downedAt.Clear();

            _countess = Revive(_countess, SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), ReckonCountess);
            _elder = Revive(_elder, SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorDialogs.VampireId), ReckonElder);
            if (_rowan != null && SotorBloodKeep.RowanJoined && SotorBloodKeep.RowanHero?.CharacterObject != null)
                _rowan = Revive(_rowan, SotorBloodKeep.RowanHero.CharacterObject, ReckonRowan);
            Vec3 table = (ReckonCountess + ReckonElder) * 0.5f;
            Stand(_player, ReckonPlayer, table);
            Stand(_countess, ReckonCountess, ReckonPlayer);
            Stand(_elder, ReckonElder, ReckonPlayer);
            Stand(_rowan, ReckonRowan, table);
            foreach (Agent a in new[] { _elder, _countess, _rowan })
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    a.Health = a.HealthLimit;
                    a.SetWatchState(Agent.WatchState.Patrolling);
                    a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                }
                catch { }
            }
            _servantBand?.Play(SotorServantBand.Pyre);
            SotorLog.Info($"Red Wedding: the reckoning is staged before the high table: {gone} left the hall, the dead left where they lie; "
                          + $"the Elder {(_elder != null && _elder.IsActive() ? "in" : "MISSING")}, the Countess {(_countess != null && _countess.IsActive() ? "in" : "MISSING")}"
                          + $"{(_rowan != null && _rowan.IsActive() ? ", Rowan by you" : "")}; the band plays The Pyre again.");
        }

        private Agent Revive(Agent was, CharacterObject who, Vec3 at)
        {
            if (was != null && was.IsActive()) return was;
            if (who == null) return was;
            try
            {
                if (who.HeroObject != null) SotorVampireHouse.FullHealth(who.HeroObject);
                Agent a = Spawn(who, Ground(at), Vec2.Forward, _ours, false);
                if (a == null) return was;
                _allies.Remove(was);
                _allies.Add(a);
                Talkable(a);
                SotorLog.Info($"Red Wedding: {who.Name} is brought back for the reckoning.");
                return a;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: {who?.Name} could not be brought back ({ex.GetType().Name}): {ex.Message}");
                return was;
            }
        }

        private void BeginTheReckoning()
        {
            Phase = Beat.AfterTalk;
            _schism = 0;
            Talk(_countess != null && _countess.IsActive() ? _countess : _elder, "after the hall");
        }

        private void Stand(Agent a, Vec3 at, Vec3 look)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                Vec3 toward = look - at;
                toward.z = 0f;
                Vec3 step = toward.LengthSquared > 0.01f ? toward.NormalizedCopy() : Vec3.Zero;
                Vec3 p = SotorTalkStaging.Ground(Mission, at) ?? SotorTalkStaging.Ground(Mission, at + step * 0.6f)
                         ?? SotorTalkStaging.Ground(Mission, at + step * 1.2f) ?? Ground(at);
                Vec2 face = (look - p).AsVec2;
                face = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
                SotorTalkStaging.Put(a, p, face);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Red Wedding: {a.Name} could not be placed for the reckoning ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Action _inBlack, _afterFade;
        private int _fade;
        private float _fadeTimer;
        private const float FadeOutTime = 0.8f, BlackTime = 1.2f, FadeInTime = 1.5f;

        private void FadeThrough(Action inBlack, Action afterFade)
        {
            _inBlack = inBlack;
            _afterFade = afterFade;
            _fade = 1;
            _fadeTimer = 0f;
        }

        private void TickFade(float dt)
        {
            _fadeTimer += dt;
            switch (_fade)
            {
                case 1:
                    Fade(true, FadeOutTime);
                    _fade = 2;
                    _fadeTimer = 0f;
                    break;
                case 2:
                    if (_fadeTimer < FadeOutTime + 0.1f) break;
                    try { _inBlack?.Invoke(); } catch (Exception ex) { SotorLog.Warn($"Red Wedding: a step in the dark failed ({ex.GetType().Name}): {ex.Message}"); }
                    _fade = 3;
                    _fadeTimer = 0f;
                    break;
                case 3:
                    if (_fadeTimer < BlackTime) break;
                    Fade(false, FadeInTime);
                    _fade = 4;
                    _fadeTimer = 0f;
                    break;
                case 4:
                    if (_fadeTimer < FadeInTime * 0.5f) break;
                    _fade = 0;
                    Action after = _afterFade;
                    _inBlack = _afterFade = null;
                    try { after?.Invoke(); } catch (Exception ex) { SotorLog.Warn($"Red Wedding: a step after the fade failed ({ex.GetType().Name}): {ex.Message}"); }
                    break;
            }
        }

        private void Fade(bool toBlack, float seconds)
        {
            try
            {
#if BL13
                var view = Mission.GetMissionBehavior<MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(seconds); else view?.BeginFadeIn(seconds);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(seconds); else ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Red Wedding: the fade failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static void WalkTo(Agent agent, Vec3 to)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                agent.Formation = null;
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, to, false);
                agent.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack);
            }
            catch { }
        }

        private void Lose()
        {
            if (Phase == Beat.Lost) return;
            Phase = Beat.Lost;
            _timer = 0f;

            Kingdom realm = _realm;
            SotorBloodPathFlow.Slain("sotor_vp2_die_wedding", () => realm?.Leader, "the Red Wedding was lost");
            SotorLog.Info("Red Wedding: your side is beaten; the clan lives.");
        }

        private void Finish()
        {
            Phase = Beat.Leaving;
            _timer = 0f;
            int schism = _schism != 0 ? _schism : SotorBloodPath.SchismElder;
            try { ApplyToTheMap(); }
            catch (Exception ex) { SotorLog.Warn($"Red Wedding: the map's consequences failed ({ex.GetType().Name}): {ex.Message}"); }
            SotorBloodPath.SetStep(SotorBloodPath.WeddingDone);
            SotorBloodPath.SetFlag(SotorBloodPath.KRoyalDone);
            SotorBloodEnd.Choose(schism);
            SotorBloodEnd.OpenTheWay();
        }

        private void ApplyToTheMap()
        {
            int dead = 0;
            Hero me = Hero.MainHero;

            Kingdom mine = Clan.PlayerClan?.Kingdom;
            bool absorbing = _realm != null && !_realm.IsEliminated && mine != null && mine != _realm && mine.RulingClan == Clan.PlayerClan
                             && !SotorElderKingdom.IsRealm(_realm) && SotorBloodPath.Flag(SotorRoyalCourtship.KKingRoad);
            bool absorbed = false;
            if (absorbing)
            {
                try { absorbed = SotorRoyalCourtship.AbsorbRealm(_realm, mine); }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: {_realm.Name} could not be absorbed ({ex.GetType().Name}): {ex.Message}"); }
            }
            foreach (Hero h in _slain)
            {
                if (h == null || !h.IsAlive) continue;

                try { if (SotorDeath.Murder(h, Hero.MainHero, false, "Red Wedding")) dead++; }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: {h.Name} could not be marked dead ({ex.GetType().Name}): {ex.Message}"); }
            }
            bool married = false;

            bool crowned = absorbed;
            if (!absorbing && _realm != null && Clan.PlayerClan?.Kingdom == _realm && _realm.RulingClan != Clan.PlayerClan)
            {
                try { ChangeRulingClanAction.Apply(_realm, Clan.PlayerClan); crowned = _realm.RulingClan == Clan.PlayerClan; }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: the crown could not pass ({ex.GetType().Name}): {ex.Message}"); }
            }
            else if (!absorbing && _realm != null && _realm.RulingClan == Clan.PlayerClan) crowned = true;
            if (_brideHero != null && me != null && me.Spouse == _brideHero)
            {

                married = true;
                if (_brideHouse != null && _brideHouse != Clan.PlayerClan)
                {
                    try { dead += CampaignBehaviors.SotorBloodKissBehavior.Current?.EndTheHouse(_brideHouse, _brideHero) ?? 0; }
                    catch (Exception ex) { SotorLog.Warn($"Red Wedding: her house could not be ended ({ex.GetType().Name}): {ex.Message}"); }
                }
            }
            else if (_brideHero != null && _brideHero.IsAlive && me != null && me.Spouse == null && _brideHero.Spouse == null)
            {

                Clan herHouse = _brideHouse ?? _brideHero.Clan;
                bool joined = false;
                try { joined = CampaignBehaviors.SotorBloodKissBehavior.Current?.BrideJoinsYou(_brideHero) == true; }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: the bride could not join your clan ({ex.GetType().Name}): {ex.Message}"); }
                if (joined && herHouse != null && herHouse != Clan.PlayerClan)
                {
                    try { dead += CampaignBehaviors.SotorBloodKissBehavior.Current?.EndTheHouse(herHouse, _brideHero) ?? 0; }
                    catch (Exception ex) { SotorLog.Warn($"Red Wedding: her house could not be ended ({ex.GetType().Name}): {ex.Message}"); }
                }
                married = CampaignBehaviors.SotorBloodEnd.Wed(me, _brideHero, "after the fight");
                if (!married)
                    SotorLog.Warn($"Red Wedding: native still refused the marriage (suitable: "
                                  + $"{Campaign.Current.Models.MarriageModel.IsCoupleSuitableForMarriage(me, _brideHero)}; her clan {_brideHero.Clan?.Name}, its leader {_brideHero.Clan?.Leader?.Name}): "
                                  + $"{CampaignBehaviors.SotorBloodEnd.WhyNoMarriage(me, _brideHero)}; tried again on the map (SotorBloodEnd.MarryTheBride).");
            }

            if (absorbing && _clan != null && _clan != Clan.PlayerClan && !_clan.IsEliminated
                && _clan.Heroes.Any(h => h != null && h != _brideHero && h.Clan == _clan && h.IsAlive && !h.IsChild && h.IsLord))
            {
                try { dead += CampaignBehaviors.SotorBloodKissBehavior.Current?.EndTheHouse(_clan, _brideHero) ?? 0; }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: the royal house could not be ended ({ex.GetType().Name}): {ex.Message}"); }
            }
            if (_seat != null && me != null && _seat.OwnerClan != Clan.PlayerClan)
            {
                try { ChangeOwnerOfSettlementAction.ApplyByDefault(me, _seat); }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: the seat could not change hands ({ex.GetType().Name}): {ex.Message}"); }
            }

            if (_realm != null && _realm.RulingClan == Clan.PlayerClan)
            {
                try
                {
                    Banner own = Clan.PlayerClan.ClanOriginalBanner;
                    if (own != null)
                    {
                        _realm.Banner = new Banner(own);
                        TaleWorlds.CampaignSystem.Party.MobileParty.MainParty?.Party?.SetVisualAsDirty();
                        SotorLog.Info($"Red Wedding: {_realm.Name} flies your banner now (your clan's own kept).");
                    }
                }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: your banner could not be raised over the realm ({ex.GetType().Name}): {ex.Message}"); }
            }

            if (_realm != null && _realm.RulingClan == Clan.PlayerClan) SotorRoyalCourtship.ClearCrownVote(_realm);
            int seatIndex = -1;
            var all = Settlement.All;
            for (int i = 0; _seat != null && i < all.Count; i++) if (all[i] == _seat) { seatIndex = i; break; }
            if (seatIndex >= 0) SotorBloodPath.Set(SotorBloodPath.KWeddingSeat, seatIndex + 1);
            TextObject note = SotorText.GetObject(crowned ? "sotor_vp2_rw_crown" : "sotor_vp2_rw_no_crown");
            note.SetTextVariable("KINGDOM", _realm?.Name ?? new TextObject(""));
            MBInformationManager.AddQuickInformation(note);
            SotorLog.Info($"Red Wedding: {dead} of {_clan?.Name} dead on the map; married {married}; the seat {_seat?.Name} now {_seat?.OwnerClan?.Name}; "
                          + $"{(crowned ? (absorbing ? "the realm is absorbed into yours" : "the crown is yours") : "no crown (your clan is not of that realm)")}.");
        }
    }
}
