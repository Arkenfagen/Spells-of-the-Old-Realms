using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Objects;
using SandBox.Objects.AnimationPoints;
using SandBox.Objects.Usables;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorVampireHouse : MissionLogic
    {
        public const string SceneId = "sotor_vampire_house";
        internal const string MissionName = "SotorVampireHouse";

        internal const string CountessId = SotorMentorHeroes.CountessId, RowanId = "sotor_vampire_rowan", ServantId = "sotor_elder_servant";

        private const string ThroneTag = "sp_throne", ElderMarker = "sp_elder", CountessSeat = "seat_countess", CountessByThrone = "sp_countess_throne";
        private const string RowanSpot = "sp_rowan", BooksSpot = "sp_servant_books", BandSpot = "sp_house_band";
        private static readonly string[] SweepSpots = { "sp_servent_sweep", "sp_servant_sweep" };

        private static readonly Vec3 TableCenter = new Vec3(29.29f, 66.96f, 21.44f);
        private const float TableReach = 2.6f;

        private const float CountessLift = 0.12f;
        private const int RowanFace = 7177, SweeperFace = 4021, BooksFace = 9313;
        private const int SweeperOutfit = 0, BooksOutfit = 4;
        private const uint ServantColor1 = 0xFF5B4A3Au, ServantColor2 = 0xFF3B3229u;

        private const int RowanHair = 2, RowanBeard = 3;
        private const float RowanHairColor = 1f / 31f;

        internal const int RowanAge = 30;

        internal static BodyProperties RowanBody(CharacterObject template)
        {
            BodyProperties b = SotorGravemootPreview.HandSetFace(template, "Ser Rowan", RowanFace, null, RowanHair, RowanBeard, RowanHairColor);
            return new BodyProperties(new DynamicBodyProperties(RowanAge, b.Weight, b.Build), b.StaticProperties);
        }

        private const int CountessHair = 23;
        private const float CountessHairColor = 22f / 31f;

        internal static BodyProperties CountessBody(CharacterObject who) =>
            SotorGravemootPreview.HandSetFace(who, "the Countess", 0, null, CountessHair, 0, CountessHairColor);

        internal static BodyProperties ServantBody(BodyProperties body, int face) =>
            SotorGravemootMarket.MakeYoung(body, SotorGravemootMarket.YoungMin
                + Math.Abs(face) % (int)(SotorGravemootMarket.YoungMax - SotorGravemootMarket.YoungMin));

        private static readonly string[] SongCultures = { "vlandia", "empire", "battania", "sturgia" };

        internal static SotorVampireHouse Current;

        private readonly List<(Agent agent, StandingPoint point)> _placed = new List<(Agent, StandingPoint)>();
        private readonly HashSet<Agent> _servants = new HashSet<Agent>();
        private readonly HashSet<Agent> _lords = new HashSet<Agent>();
        private readonly List<Agent> _band = new List<Agent>();
        private readonly Dictionary<Agent, float> _walking = new Dictionary<Agent, float>();
        private Agent _elder, _rowan, _countess;
        private StandingPoint _countessSeat;
        private bool _filled, _dinner;
        private float _check;
        private int _lifts;

        private Agent _autoTalk;
        private float _autoTalkIn = -1f;

        private static readonly HarmonyLib.AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            HarmonyLib.AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        internal static Agent ElderAgent => Current?._elder;
        internal static Agent RowanAgent => Current?._rowan;
        internal static Agent CountessAgent => Current?._countess;
        internal static IEnumerable<Agent> LordAgents => Current != null ? (IEnumerable<Agent>)Current._lords : Array.Empty<Agent>();
        internal static Agent AnyLord => Current?._lords.FirstOrDefault(a => a != null && a.IsActive());
        internal static bool DinnerSet => Current?._dinner == true;

        private bool _vialsDue;
        internal static bool VialsDue => Current?._vialsDue == true;
        internal static bool SparJustEnded { get; set; }

        internal static bool SparPlayerWon { get; private set; }

        internal static void StartSpar() => Current?.AfterTalk("Rowan's spar", Current.BeginSpar);

        private Action _afterTalk;
        private string _afterTalkWhat;

        private void AfterTalk(string what, Action action)
        {
            _afterTalk += action;
            _afterTalkWhat = what;
        }

        private void TickAfterTalk()
        {
            if (_afterTalk == null || Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            Action a = _afterTalk;
            _afterTalk = null;
            Try(_afterTalkWhat ?? "a step after the talk", a);
        }

        internal static void EndTheDinner() => Current?.Try("the end of the dinner", Current.EndDinner);

        private StandingPoint _rowanDummy;

        internal static void RowanToDummy() => Current?.AfterTalk("Rowan to the dummies", () =>
        {
            var me = Current;
            if (me?._rowan == null || !me._rowan.IsActive() || me._rowanDummy == null) return;
            int i = me._placed.FindIndex(p => p.agent == me._rowan);
            if (i < 0 || me._placed[i].point == me._rowanDummy) return;
            me._placed[i] = (me._rowan, me._rowanDummy);
            try { if (me._rowan.CurrentlyUsedGameObject != null) me._rowan.StopUsingGameObject(true); } catch { }
            SotorLog.Info("Vampire house: Rowan walks from the throne to his dummies.");
        });

        private const string HouseDummyName = "sotor_training_dummy", DummyArmorName = "training_dummy_armor";
        private SotorDummyPractice _rowanPractice;
        private Vec3 _rowanDummyAt;

        private bool RowanAtDummy => _rowanPractice != null && _rowan != null && _rowanDummy != null
                                     && _placed.Exists(p => p.agent == _rowan && p.point == _rowanDummy);

        private void SetUpRowanPractice()
        {
            if (_rowanDummy == null) return;
            Vec3 from = _rowanDummy.GameEntity.GlobalPosition;
            var all = new List<GameEntity>();
            Mission.Scene.GetEntities(ref all);
            var dummies = all.Where(e => e != null && e.Parent == null && e.Name == HouseDummyName).ToList();
            if (dummies.Count == 0)
            {
                SotorLog.Warn("Vampire house: no training dummy found; Rowan keeps to his spot's idle.");
                return;
            }
            GameEntity armored = dummies.FirstOrDefault(d => d.GetChildren().Any(c => c != null && c.Name == DummyArmorName))
                                 ?? dummies.OrderBy(d => d.GlobalPosition.AsVec2.DistanceSquared(from.AsVec2)).First();
            var row = new List<GameEntity> { armored };
            row.AddRange(dummies.Where(d => d != armored).OrderBy(d => d.GlobalPosition.AsVec2.DistanceSquared(armored.GlobalPosition.AsVec2)).Take(1));
            Vec2 face = SotorDummyPractice.YardFacing(row, from);
            _rowanDummyAt = new Vec3(armored.GlobalPosition.x, armored.GlobalPosition.y, from.z);
            _rowanPractice = new SotorDummyPractice("Vampire house") { Target = armored, Dummy = _rowanDummyAt, Face = face, WalkHome = true };
            SotorLog.Info($"Vampire house: Rowan's dummy at ({_rowanDummyAt.x:0.00}, {_rowanDummyAt.y:0.00}){(row.Count > 1 ? "" : " (no second dummy for the row)")}, faced ({face.x:0.00}, {face.y:0.00}).");
        }

        private void TickRowanPractice(float dt)
        {
            if (_rowanPractice == null) return;
            Agent who = RowanAtDummy && _rowan.IsActive() ? _rowan : null;
            if (!ReferenceEquals(_rowanPractice.Agent, who))
            {
                _rowanPractice.Agent = who;
                if (who != null)
                {
                    float reach = SotorDummyPractice.ReachOf(null, who.SpawnEquipment);
                    _rowanPractice.Home = SotorDummyPractice.PracticeSpot(_rowanDummyAt, _rowanPractice.Face, _rowanDummyAt.z, reach);
                    SotorLog.Info($"Vampire house: Rowan practices at his dummy, {reach:0.00} m in front of it.");
                }
            }
            if (who == null) return;
            bool talking = Campaign.Current?.ConversationManager?.IsConversationInProgress == true;
            bool held = _fade != 0 || _spar != Spar.None || _sparStarting || _autoTalk != null || _mistDemo;

            if (!talking && !held && who.CurrentlyUsedGameObject != null)
            {
                try { who.StopUsingGameObject(true); } catch { }
            }
            if (!_rowanPractice.Tick(dt, held, talking))
            {
                _rowanPractice = null;
                SotorLog.Info("Vampire house: Rowan back to his spot's idle.");
            }
        }

        internal static void CountessToCouch() => Current?.AfterTalk("the Countess to her couch", () =>
        {
            var me = Current;
            if (me?._countess == null || !me._countess.IsActive() || me._countessSeat == null) return;
            int i = me._placed.FindIndex(p => p.agent == me._countess);
            if (i < 0 || me._placed[i].point == me._countessSeat) return;
            me._placed[i] = (me._countess, me._countessSeat);
            try { if (me._countess.CurrentlyUsedGameObject != null) me._countess.StopUsingGameObject(true); } catch { }
            SotorLog.Info("Vampire house: the Countess walks to her couch.");
        });

        internal static void SendCountessAway() => Current?.AfterTalk("the Countess leaves", () =>
        {
            var me = Current;
            Agent c = me?._countess;
            if (c == null || !c.IsActive()) return;
            me._placed.RemoveAll(p => p.agent == c);
            me._walking.Remove(c);
            var talk = me.Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk != null) Uninteractable(talk).Add(c);
            try { if (c.CurrentlyUsedGameObject != null) c.StopUsingGameObject(true); } catch { }
            me._countessBats = new SotorBatsExit(me.Mission, c, "Vampire house");
            me._countessBats.Burst();
            me._countessBats.FlyTo(me.DoorSpot);
            me._countess = null;
        });

        private SotorBatsExit _countessBats;

        internal static void SendElderAway() => Current?.AfterTalk("the Elder leaves", () =>
        {
            Current.WalkOut(Current._elder, "the Elder");
            Current._elder = null;
        });

        private const float LeaveReach = 2.0f, LeaveWalkFor = 12f;
        private readonly List<(Agent agent, string who, float since, float limit)> _leaving = new List<(Agent, string, float, float)>();

        private void WalkOut(Agent agent, string who)
        {
            if (agent == null || !agent.IsActive()) return;
            _placed.RemoveAll(p => p.agent == agent);
            _walking.Remove(agent);
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk != null) Uninteractable(talk).Add(agent);
            try { if (agent.CurrentlyUsedGameObject != null) agent.StopUsingGameObject(true); } catch { }
            Vec3 door = DoorSpot;
            float limit = LeaveWalkFor + agent.Position.Distance(door);
            _leaving.Add((agent, who, Mission.CurrentTime, limit));
            SotorLog.Info($"Vampire house: {who} walks out, {agent.Position.Distance(door):0.0} m to the front door.");
        }

        private Vec3 DoorSpot
        {
            get
            {
                var tour = SotorSceneTourMission.Scenes.FirstOrDefault(s => s.Id == SceneId);
                return tour?.Spawn ?? Agent.Main?.Position ?? Vec3.Zero;
            }
        }

        private void TickLeaving()
        {
            if (_leaving.Count == 0) return;
            Vec3 door = DoorSpot;
            float now = Mission.CurrentTime;
            for (int i = _leaving.Count - 1; i >= 0; i--)
            {
                var (agent, who, since, limit) = _leaving[i];
                if (agent == null || !agent.IsActive())
                {
                    _leaving.RemoveAt(i);
                    continue;
                }
                float d = agent.Position.AsVec2.Distance(door.AsVec2);
                if (d <= LeaveReach || now - since > limit)
                {
                    _leaving.RemoveAt(i);
                    try { agent.DisableScriptedMovement(); } catch { }
                    Try($"{who} out of the door", () => SotorGravemootPreview.LeaveSeatAndFade(agent, false));
                    SotorLog.Info($"Vampire house: {who} left by the front door ({(d <= LeaveReach ? "reached it" : $"stopped {d:0.0} m short after {now - since:0} s")}).");
                    continue;
                }
                WorldPosition to = new WorldPosition(Mission.Scene, UIntPtr.Zero, door, false);
                agent.SetScriptedPosition(ref to, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
            }
        }

        internal static bool IsServant(IAgent agent) => Current != null && agent is Agent a && Current._servants.Contains(a);

        public static Mission Open()
        {
            SotorMentorHeroes.Elder();
            if (!SotorBloodPath.OnPath || SotorBloodPath.CountessAtHouse) SotorMentorHeroes.Countess();
            var scene = SotorSceneTourMission.Scenes.First(s => s.Id == SceneId);
            return SotorSceneTourMission.Open(scene, MissionName, SotorGravemootMarket.AtNight,
                new MissionConversationLogic(), new AgentHumanAILogic(), new SotorVampireHouse());
        }

        public SotorVampireHouse()
        {
            Current = this;
            SparJustEnded = false;
        }

        private const float FrontDoorWidth = 1.6f, FrontDoorHeight = 2.6f;

        private void PlaceFrontDoor()
        {
            var tour = SotorSceneTourMission.Scenes.FirstOrDefault(s => s.Id == SceneId);
            if (tour == null) return;
            SotorArenaExitDoor door = SotorArenaExitDoor.PlaceFacing(Mission.Scene, "the house's front door", tour.Spawn,
                new Vec2(-tour.Facing.x, -tour.Facing.y), FrontDoorWidth, FrontDoorHeight, "sotor_vp2_house_door_leave", out string how);
            if (door == null)
            {
                SotorLog.Warn("Vampire house: the front door could not be made; Tab still leaves.");
                return;
            }
            _frontDoor = door;
            door.Open = !_dinner;
            door.OnLeave = () =>
            {
                Mission mission = Mission;
                SotorNextFrame.Run(() =>
                {
                    try { if (Mission.Current == mission && mission != null && !mission.MissionEnded) mission.EndMission(); }
                    catch (Exception ex) { SotorLog.Warn($"Vampire house: leaving by the door failed ({ex.GetType().Name}): {ex.Message}"); }
                });
            };
            SotorLog.Info($"Vampire house: the front door leaves ({how}).");
        }

        private float _noLeaveSaidAt = -10f;

        public override InquiryData OnEndMissionRequest(out bool canLeave)
        {
            canLeave = !_dinner;
            if (!canLeave && Mission.CurrentTime - _noLeaveSaidAt > 3f)
            {
                _noLeaveSaidAt = Mission.CurrentTime;
                InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_vp2_house_no_leave")));
                SotorLog.Info("Vampire house: Tab refused during the dinner.");
            }
            return null;
        }

        private SotorArenaExitDoor _frontDoor;

        private void TickDoor()
        {
            if (_frontDoor != null) _frontDoor.Open = !_dinner;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { _countessBats?.End(); } catch { }

            if (_fade != 0)
            {
                _fade = 0;
                _inBlack = _afterFade = null;
                FadeIn(0.3f);
                SotorLog.Info("Vampire house: the mission ended during a fade; the screen faded back in.");
            }
            if (Current == this) Current = null;
        }

        public override void OnMissionTick(float dt)
        {
            if (!_filled)
            {
                _filled = true;
                Try("the house's people", Fill);
                Try("the front door", PlaceFrontDoor);
                return;
            }
            TickAfterTalk();
            TickFade(dt);
            TickSpar(dt);
            TickGuests(dt);
            TickDoor();
            TickDrinking(dt);
            TickAutoTalk(dt);
            TickBandSound();
            TickLeaving();
            _countessBats?.Tick(dt);
            if (_spar == Spar.None) KeepPlaced(dt);
            TickRowanPractice(dt);
        }

        private static bool Tour => !SotorBloodPath.OnPath;

        private void Fill()
        {
            int step = SotorBloodPath.Step;
            var points = Points().ToList();

            GameEntity elderArrow = Mission.Scene.FindEntityWithName(ElderMarker);
            Vec3 near = elderArrow != null ? elderArrow.GlobalPosition : Agent.Main?.Position ?? Vec3.Zero;
            StandingPoint throne = points.Where(p => p.machine is Chair && HasTag(p.point, p.machine, ThroneTag))
                .OrderBy(p => p.point.GameEntity.GlobalPosition.DistanceSquared(near))
                .Select(p => p.point).FirstOrDefault();

            if (Tour || SotorBloodPath.ElderAtHouse)
                _elder = Place(throne, SotorMentorDialogs.VampireId, "the Elder", true, -1, -1, false);

            _dinner = !Tour && (step == SotorBloodPath.FiveRecruited || step == SotorBloodPath.Dinner);
            Try("the dinner plates", () => ShowDinnerPlates(_dinner || Tour));
            Try("the banners", PaintBanners);
            Try("the band's spot", () => ShowBandSpot(_dinner || Tour));

            _vialsDue = !Tour && SotorBloodPathDialogs.DragonBloodReady;
            if (Tour || SotorBloodPath.CountessAtHouse)
            {
                _countessSeat = Named(points, CountessSeat);

                bool byThrone = (_dinner && step == SotorBloodPath.FiveRecruited) || _vialsDue
                                || (!Tour && (step == SotorBloodPath.Freed || (step == SotorBloodPath.Report && !SotorBloodPath.Waiting)));
                StandingPoint at = byThrone ? Named(points, CountessByThrone) ?? _countessSeat : _countessSeat;
                _countess = Place(at, CountessId, "the Countess", true, -1, -1, false);
            }

            List<StandingPoint> chairs = _dinner ? TableChairs(points) : new List<StandingPoint>();
            bool rowanHere = Tour || SotorBloodPath.RowanAtHouse;
            _rowanDummy = Named(points, RowanSpot);
            Try("Rowan's dummy", SetUpRowanPractice);
            if (rowanHere)
            {

                bool byThrone = !Tour && step == SotorBloodPath.FeastDone;
                StandingPoint spot = _dinner && chairs.Count > 0 ? Take(chairs)
                    : byThrone ? Named(points, CountessByThrone) ?? _rowanDummy : _rowanDummy;

                Hero rowanHero = Tour ? SotorHunterHideout.RowanAnyState : SotorHunterHideout.RowanForHouse();
                if (rowanHero != null && rowanHero.IsAlive && rowanHero.CharacterObject != null)
                    _rowan = Place(spot, rowanHero.CharacterObject, "Rowan (his hero)", false, RowanFace, -1, false);
                else
                    SotorLog.Warn("Vampire house: Rowan's hero could not be had; Rowan is not placed.");
            }
            else if (step >= SotorBloodPath.Freed && step < SotorBloodPath.KeepOurs
                     && SotorBloodPath.Get(SotorBloodPath.KRowanFate) == SotorBloodPath.RowanJoined)
            {
                CharacterObject hero = RowanHeroCharacter();
                if (hero != null) _rowan = Place(Named(points, RowanSpot), hero, "Rowan (his hero)", true, -1, -1, false);
            }

            if (_dinner) { SeatLords(chairs); LordsDrink(); }

            bool bandPlays = _dinner || Tour;
            if (!bandPlays) PlaceServants(points);
            else Try("the band", StartBand);

            SetWhoTalks();
            SotorLog.Info($"Vampire house: step {step}, dinner {_dinner}; {_placed.Count} placed ({_lords.Count} lord(s), {_band.Count} musician(s), "
                          + $"{_servants.Count} servant(s)).");

            if (_dinner && SotorBloodPath.Flag(SotorBloodPath.KMistGiven) && !SotorBloodPath.Flag(SotorBloodPath.KMistUsed)) MistDemo();

            if (!Tour && step == SotorBloodPath.FeastDone)
                AutoTalk(_elder, 0.5f, ElderTalkRange);
        }

        private const float ElderTalkRange = 3.2f;

        private const string BannerTag = "bd_banner_b", BloodDragonArt = "sotor_blood_dragon_field";

        private void PaintBanners() => PaintBloodDragonBanners(Mission.Scene, "Vampire house");

        internal static void PaintBloodDragonBanners(Scene scene, string where)
        {
            List<GameEntity> banners = scene?.FindEntitiesWithTag(BannerTag)?.ToList() ?? new List<GameEntity>();
            if (banners.Count == 0)
            {
                SotorLog.Info($"{where}: no bd_banner_b banners to paint.");
                return;
            }
            Texture art = Texture.GetFromResource(BloodDragonArt);
            if (art == null)
            {
                SotorLog.Warn($"{where}: the texture {BloodDragonArt} is not loaded; the banners stay plain.");
                return;
            }
            int painted = 0;
            foreach (GameEntity entity in banners)
            {
                Mesh mesh = entity?.GetFirstMesh();
                if (mesh == null) continue;
                Material material = mesh.GetMaterial().CreateCopy();
                material.SetTexture(Material.MBTextureType.DiffuseMap2, art);
                uint flag = (uint)material.GetShader().GetMaterialShaderFlagMask("use_tableau_blending", true);
                material.SetShaderFlags(material.GetShaderFlags() | flag);
                mesh.SetMaterial(material);
                painted++;
            }
            SotorLog.Info($"{where}: {painted} of {banners.Count} banner(s) carry the Blood Dragon.");
        }

        internal static void PaintKeepBanners(Scene scene, string where)
        {
            Banner banner = CampaignBehaviors.SotorBloodPath.AtLeast(CampaignBehaviors.SotorBloodPath.Ascended) ? Clan.PlayerClan?.Banner : null;
            if (banner == null) { PaintBloodDragonBanners(scene, where); return; }
            List<GameEntity> banners = scene?.FindEntitiesWithTag(BannerTag)?.ToList() ?? new List<GameEntity>();
            if (banners.Count == 0) { SotorLog.Info($"{where}: no bd_banner_b banners to paint."); return; }
            try
            {
                var info = TaleWorlds.MountAndBlade.View.Tableaus.Thumbnails.BannerDebugInfo.CreateManual("SotorKeepBanners");
                TaleWorlds.MountAndBlade.View.BannerVisualExtensions.GetTableauTextureLarge(banner, info, tex =>
                {
                    try
                    {
                        if (tex == null || Mission.Current?.Scene != scene) return;
                        int painted = 0;
                        foreach (GameEntity entity in banners)
                        {
                            Mesh mesh = entity?.GetFirstMesh();
                            if (mesh == null) continue;
                            Material material = mesh.GetMaterial().CreateCopy();
                            material.SetTexture(Material.MBTextureType.DiffuseMap2, tex);
                            uint flag = (uint)material.GetShader().GetMaterialShaderFlagMask("use_tableau_blending", true);
                            material.SetShaderFlags(material.GetShaderFlags() | flag);
                            mesh.SetMaterial(material);
                            painted++;
                        }
                        SotorLog.Info($"{where}: {painted} of {banners.Count} banner(s) fly your clan's banner (Grand Master).");
                    }
                    catch (Exception ex) { SotorLog.Warn($"{where}: your clan's banner could not be painted ({ex.GetType().Name}): {ex.Message}"); }
                });
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{where}: your clan's banner failed ({ex.GetType().Name}): {ex.Message}; the Blood Dragon instead.");
                PaintBloodDragonBanners(scene, where);
            }
        }

        private const string DinnerPlatePrefab = "sotor_tor_TOW_VC_Dead_Plate_a", DinnerGobletPrefab = "bd_goblet_sturgia_a", PlateDecal = "_decal";
        private const float DinnerPlateReach = 2.4f, DinnerTableHeight = 1.5f, DecalAway = 100f;
        private readonly Dictionary<GameEntity, MatrixFrame> _decalHome = new Dictionary<GameEntity, MatrixFrame>();

        private void ShowDinnerPlates(bool show)
        {
            var all = new List<GameEntity>();
            Mission.Scene.GetEntities(ref all);
            int n = 0, goblets = 0, decals = 0;
            foreach (GameEntity e in all)
            {
                if (e == null || e.Parent != null) continue;
                string prefab = e.GetPrefabName();
                bool goblet = prefab == DinnerGobletPrefab;
                if (prefab != DinnerPlatePrefab && !goblet) continue;
                if (e.GlobalPosition.AsVec2.Distance(TableCenter.AsVec2) > DinnerPlateReach) continue;
                if (Math.Abs(e.GlobalPosition.z - TableCenter.z) > DinnerTableHeight) continue;
                e.SetVisibilityExcludeParents(show);
                if (goblet) goblets++;
                else n++;
                foreach (GameEntity child in e.GetChildren())
                {
                    if (child == null || child.Name != PlateDecal) continue;
                    if (!_decalHome.TryGetValue(child, out MatrixFrame home))
                    {
                        home = child.GetFrame();
                        _decalHome[child] = home;
                    }
                    MatrixFrame at = home;
                    if (!show) at.origin.z -= DecalAway;
                    child.SetFrame(ref at, true);
                    decals++;
                }
            }
            SotorLog.Info($"Vampire house: {n} dinner plate(s), {goblets} goblet(s) and {decals} blood decal(s) {(show ? "shown" : "hidden")}.");
        }

        private void ShowBandSpot(bool show)
        {
            MusicianGroup band = Mission.MissionObjects.OfType<MusicianGroup>()
                .OrderBy(m => m.GameEntity.GlobalPosition.DistanceSquared(BandAt())).FirstOrDefault();
            if (band == null) return;
            WeakGameEntity root = band.GameEntity;
            root.SetVisibilityExcludeParents(show);
            root.SetPhysicsState(show, true);
            int points = 0;
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (!IsUnder(machine.GameEntity, root)) continue;
                foreach (StandingPoint point in machine.StandingPoints)
                {
                    point.IsDeactivated = !show;
                    points++;
                }
            }
            SotorLog.Info($"Vampire house: the band's spot {(show ? "shown" : "hidden")} ({points} seat(s) and music point(s)).");
        }

        private static bool IsUnder(WeakGameEntity e, WeakGameEntity root)
        {
            for (WeakGameEntity at = e; at.IsValid; at = at.Parent)
                if (at.Equals(root)) return true;
            return false;
        }

        private const string DrinkLoop = "act_sit_and_drink_idle", DrinkMug = "sotor_hand_drink_mug";
        private static readonly HarmonyLib.AccessTools.FieldRef<AnimationPoint, ActionIndexCache> SeatLoop =
            HarmonyLib.AccessTools.FieldRefAccess<AnimationPoint, ActionIndexCache>("LoopStartActionCode");
        private static readonly HarmonyLib.AccessTools.FieldRef<AnimationPoint, ActionIndexCache> SeatPairLoop =
            HarmonyLib.AccessTools.FieldRefAccess<AnimationPoint, ActionIndexCache>("PairLoopStartActionCode");
        private readonly List<(Agent agent, AnimationPoint seat, float speed)> _drinkers = new List<(Agent, AnimationPoint, float)>();
        private readonly HashSet<Agent> _mugged = new HashSet<Agent>();
        private float _drinkCheck;

        private void LordsDrink()
        {
            foreach (Agent lord in _lords)
            {
                if (lord == null || _drinkers.Any(d => d.agent == lord)) continue;
                int i = _placed.FindIndex(p => p.agent == lord);
                if (i < 0 || !(_placed[i].point is AnimationPoint seat)) continue;
                _drinkers.Add((lord, seat, MBRandom.RandomFloatRanged(0.85f, 1.1f)));
            }
            SotorLog.Info($"Vampire house: {_drinkers.Count} lord(s) drink at the table ({DrinkLoop}, {DrinkMug}).");
        }

        private void TickDrinking(float dt)
        {
            if (_drinkers.Count == 0 || !_dinner) return;
            _drinkCheck += dt;
            if (_drinkCheck < 0.5f) return;
            _drinkCheck = 0f;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            try
            {
                ActionIndexCache drink = ActionIndexCache.Create(DrinkLoop);
                foreach (var (agent, seat, speed) in _drinkers)
                {
                    if (agent == null || !agent.IsActive()) continue;
                    if (SeatLoop(seat) != drink)
                    {
                        SeatLoop(seat) = drink;
                        SeatPairLoop(seat) = drink;
                    }
                    if (agent.CurrentlyUsedGameObject != seat || !seat.IsArriveActionFinished) continue;
                    if (_mugged.Add(agent))
                    {
                        try { agent.AddSynchedPrefabComponentToBone(DrinkMug, agent.AgentVisuals.GetRealBoneIndex(HumanBone.ItemR)); }
                        catch (Exception ex) { SotorLog.Warn($"Vampire house: a lord's mug failed ({ex.GetType().Name}): {ex.Message}"); }
                    }
                    if (agent.GetCurrentAction(0) == drink) continue;
                    agent.SetActionChannel(0, drink, true, (AnimFlags)0, 0f, speed, -0.2f, 0.4f, MBRandom.RandomFloat, false, -0.2f, 0, true);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: keeping the lords drinking failed ({ex.GetType().Name}): {ex.Message}");
                _drinkers.Clear();
            }
        }

        private void SeatLords(List<StandingPoint> chairs)
        {
            foreach (Hero lord in SotorBloodPath.TurnedLords().Take(SotorBloodPath.LordsNeeded))
            {
                if (chairs.Count == 0) break;
                Agent a = Place(Take(chairs), lord.CharacterObject, "a turned lord, " + lord.Name, true, -1, -1, false);
                if (a != null) _lords.Add(a);
            }
        }

        internal static void SetTheTable() => Current?.Try("the table set", Current.SetTable);

        private void SetTable()
        {
            FadeThrough(() =>
            {
                var points = Points().ToList();
                var chairs = TableChairs(points).Where(p => !p.HasUser).ToList();
                _dinner = true;
                Try("the dinner plates", () => ShowDinnerPlates(true));
                if (_rowan != null && _rowan.IsActive() && chairs.Count > 0)
                {
                    CharacterObject rowan = _rowan.Character as CharacterObject;
                    RemoveAgent(_rowan);
                    _rowan = Place(Take(chairs), rowan, "Rowan (at the table)", true, RowanFace, -1, false);
                }
                StandingPoint byThrone = Named(points, CountessByThrone);
                if (_countess != null && _countess.IsActive()) RemoveAgent(_countess);
                SotorMentorHeroes.Countess();
                _countessSeat = _countessSeat ?? Named(points, CountessSeat);
                _countess = Place(byThrone ?? _countessSeat, CountessId, "the Countess (by the throne)", true, -1, -1, false);
                SeatLords(chairs);
                LordsDrink();
                Try("the band's spot", () => ShowBandSpot(true));

                foreach (Agent servant in _servants.ToList()) RemoveAgent(servant);
                _servants.Clear();
                if (_band.Count == 0) StartBand();
                SetWhoTalks();
                SotorLog.Info($"Vampire house: the table set ({_lords.Count} lord(s), {_band.Count} musician(s)).");
            }, () => AutoTalk(_elder, 0.5f));
        }

        private static CharacterObject RowanHeroCharacter()
        {
            try
            {
                var t = typeof(SotorVampireHouse).Assembly.GetType("SOTOR.CampaignBehaviors.SotorHunterHideout");
                var p = t?.GetProperty("RowanHero", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (p?.GetValue(null) is Hero h && h.IsAlive) return h.CharacterObject;
                var m = t?.GetMethod("RowanHero", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (m != null && m.GetParameters().All(x => x.IsOptional) && m.Invoke(null, m.GetParameters().Select(x => x.DefaultValue).ToArray()) is Hero h2 && h2.IsAlive)
                    return h2.CharacterObject;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: Rowan's hero not found through the hideout part ({ex.GetType().Name}): {ex.Message}");
            }

            Hero any = Hero.AllAliveHeroes.FirstOrDefault(h => h.CharacterObject?.OriginalCharacter?.StringId == RowanId
                                                               || (h.StringId != null && h.StringId.StartsWith(RowanId, StringComparison.Ordinal)));
            return any?.CharacterObject;
        }

        private static StandingPoint Take(List<StandingPoint> list)
        {
            StandingPoint p = list[0];
            list.RemoveAt(0);
            return p;
        }

        private static List<StandingPoint> TableChairs(List<(StandingPoint point, UsableMachine machine)> points) =>
            points.Where(p => p.machine is Chair && !HasTag(p.point, p.machine, ThroneTag))
                .Where(p =>
                {
                    Vec3 at = p.point.GameEntity.GlobalPosition;
                    return at.AsVec2.Distance(TableCenter.AsVec2) < TableReach && Math.Abs(at.z - TableCenter.z) < 0.8f;
                })
                .OrderBy(p => p.point.GameEntity.GlobalPosition.y).ThenBy(p => p.point.GameEntity.GlobalPosition.x)
                .Select(p => p.point).ToList();

        private IEnumerable<(StandingPoint point, UsableMachine machine)> Points()
        {
            var seen = new HashSet<StandingPoint>();
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (!(machine is Chair || machine is UsablePlace)) continue;
                if (machine.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                IEnumerable<StandingPoint> list = machine.StandingPoints;
                if (machine is Chair)
                {
                    StandingPoint one = machine.StandingPoints.FirstOrDefault(p => p.GameEntity.Name.Contains("front") && !p.GameEntity.HasTag("alternative"))
                                        ?? machine.StandingPoints[0];
                    list = new[] { one };
                }
                foreach (StandingPoint point in list)
                    if (point != null && seen.Add(point)) yield return (point, machine);
            }
        }

        private static StandingPoint Named(List<(StandingPoint point, UsableMachine machine)> points, string name) =>
            points.Where(p => Names(p.point).Contains(name)).Select(p => p.point).FirstOrDefault();

        private static List<string> Names(StandingPoint point)
        {
            var names = new List<string>();
            var e = point.GameEntity;
            for (int depth = 0; depth < 8 && e != null && e.IsValid; depth++)
            {
                if (!string.IsNullOrEmpty(e.Name)) names.Add(e.Name);
                e = e.Parent;
            }
            return names;
        }

        private static bool HasTag(StandingPoint point, UsableMachine machine, string tag) =>
            machine.GameEntity.HasTag(tag) || point.GameEntity.HasTag(tag)
            || (point.GameEntity.Parent != null && point.GameEntity.Parent.IsValid && point.GameEntity.Parent.HasTag(tag));

        private static string Describe(StandingPoint point)
        {
            Vec3 at = point.GameEntity.GlobalPosition;
            return $"{string.Join("/", Names(point).Take(3))} ({at.x:0.0}, {at.y:0.0}, {at.z:0.0})";
        }

        private Agent Place(StandingPoint point, string id, string what, bool civilian, int face, int outfit, bool servant)
        {
            CharacterObject who = SotorGravemootPreview.Character(id);
            if (who == null)
            {
                SotorLog.Warn($"Vampire house: no character {id} for {what}.");
                return null;
            }
            return Place(point, who, what, civilian, face, outfit, servant);
        }

        private Agent Place(StandingPoint point, CharacterObject who, string what, bool civilian, int face, int outfit, bool servant)
        {
            if (point == null)
            {
                SotorLog.Warn($"Vampire house: no spot for {what}; not placed.");
                return null;
            }
            if (who == null) return null;
            Agent agent = Spawn(who, point.GameEntity.GetGlobalFrame(), civilian, face, outfit, servant ? Kind.Servant : Kind.Cast);
            try
            {
                agent.UseGameObject(point, -1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: {what} could not take {Describe(point)} ({ex.GetType().Name}): {ex.Message}");
            }
            _placed.Add((agent, point));
            if (servant) _servants.Add(agent);
            SotorLog.Info($"Vampire house: {what} ({who.StringId}) at {Describe(point)}.");
            return agent;
        }

        private enum Kind { Cast, Servant, Musician }

        private Agent Spawn(CharacterObject who, MatrixFrame frame, bool civilian, int face, int outfitIndex, Kind kind)
        {

            bool armored = kind == Kind.Cast;
            if (armored) civilian = false;
            bool keepWeapons = who.StringId == RowanId || (who.IsHero && who.HeroObject == SotorHunterHideout.RowanAnyState);
            Vec2 facing = frame.rotation.f.AsVec2;
            if (facing.LengthSquared < 0.01f) facing = Vec2.Forward;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(Mission.PlayerTeam)
                .InitialPosition(frame.origin + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(facing.Normalized())
                .NoHorses(true)
                .CivilianEquipment(civilian)
                .Controller(AgentControllerType.AI);
            if (!who.IsHero)
            {
                Equipment outfit = Outfit(who, civilian, outfitIndex);
                if (outfit != null && armored && !keepWeapons) outfit = Unarmed(outfit);
                if (outfit != null) build.Equipment(outfit);
                BodyProperties body = who.StringId == RowanId ? RowanBody(who)
                    : who.StringId == CountessId ? CountessBody(who)
                    : who.GetBodyProperties(outfit, face >= 0 ? face : MBRandom.RandomInt(100000));

                if (who.StringId == ServantId) SotorGravemootMarket.WithBody(build, ServantBody(body, face));
                else SotorGravemootMarket.WithBody(build, body);
                if (kind != Kind.Cast)
                {
                    Monster monster = null;
                    try { monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, "_settlement"); } catch { }
                    if (monster != null) build.Monster(monster);
                }
                if (kind == Kind.Servant || who.StringId == ServantId) build.ClothingColor1(ServantColor1).ClothingColor2(ServantColor2);
            }

            bool bareheaded = who.StringId == SotorMentorDialogs.VampireId;
            if (!who.IsHero && bareheaded && build.AgentOverridenSpawnEquipment != null)
            {
                Equipment gear = build.AgentOverridenSpawnEquipment.Clone(false);
                gear[EquipmentIndex.Head] = EquipmentElement.Invalid;
                build.Equipment(gear);
            }
            if (who.IsHero && bareheaded)
            {
                Equipment gear = (civilian ? who.HeroObject.CivilianEquipment : who.HeroObject.BattleEquipment)?.Clone(false);
                if (gear != null)
                {
                    gear[EquipmentIndex.Head] = EquipmentElement.Invalid;
                    if (armored) gear = Unarmed(gear);
                    build.Equipment(gear);
                }
            }
            else if (who.IsHero && armored && !keepWeapons && who.HeroObject.BattleEquipment != null)
            {
                build.Equipment(Unarmed(who.HeroObject.BattleEquipment));
            }

            if (keepWeapons && who.IsHero) FullHealth(who.HeroObject);
            Agent agent = Mission.SpawnAgent(build);
            if (keepWeapons && who.IsHero) agent.Health = agent.HealthLimit;

            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); }
            catch (Exception ex) { SotorLog.Warn($"Vampire house: {who.StringId}'s navigator failed ({ex.GetType().Name}): {ex.Message}"); }
            SotorMythicBaseMission.GiveBandActions(agent, kind == Kind.Musician ? "_musician" : "_villager");
            agent.FadeIn();
            return agent;
        }

        internal static void FullHealth(Hero h)
        {
            try { if (h != null && h.IsAlive && h.HitPoints < h.MaxHitPoints) h.HitPoints = h.MaxHitPoints; } catch { }
        }

        private static Equipment Unarmed(Equipment source)
        {
            Equipment gear = source.Clone(false);
            for (int i = (int)EquipmentIndex.WeaponItemBeginSlot; i <= (int)EquipmentIndex.ExtraWeaponSlot; i++)
                gear[(EquipmentIndex)i] = EquipmentElement.Invalid;
            return gear;
        }

        private static Equipment Outfit(CharacterObject who, bool civilian, int index)
        {
            var list = (civilian ? who.CivilianEquipments : who.BattleEquipments).Where(e => e != null).ToList();
            if (list.Count == 0) return civilian ? who.FirstBattleEquipment : who.FirstCivilianEquipment;
            return index >= 0 && index < list.Count ? list[index] : list[0];
        }

        private void SetWhoTalks()
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk == null)
            {
                SotorLog.Warn("Vampire house: no conversation logic; nobody can be talked to.");
                return;
            }
            foreach (Agent agent in _band) Uninteractable(talk).Add(agent);
        }

        private void StartBand()
        {
            MusicianGroup band = Mission.MissionObjects.OfType<MusicianGroup>()
                .OrderBy(m => m.GameEntity.GlobalPosition.DistanceSquared(BandAt())).FirstOrDefault();
            if (band == null)
            {
                SotorLog.Warn($"Vampire house: no band (MusicianGroup at {BandSpot}).");
                return;
            }

            CharacterObject servant = SotorGravemootPreview.Character(ServantId);
            CharacterObject musician = Musician() ?? servant;
            if (musician == null)
            {
                SotorLog.Warn("Vampire house: no musician character; no band.");
                return;
            }
            int[] servantFaces = { SweeperFace, BooksFace }, servantOutfits = { SweeperOutfit, BooksOutfit };
            int played = 0;
            List<SettlementMusicData> songs = BandSongs();
            if (songs.Count == 0)
            {
                SotorLog.Warn("Vampire house: none of the human cultures' songs are loaded; no band.");
                return;
            }
            band.SetPlayList(songs);
            _bandGroup = band;
            foreach (PlayMusicPoint point in band.StandingPoints.OfType<PlayMusicPoint>())
            {
                if (point.GameEntity.Parent != null && point.GameEntity.Parent.IsValid && point.GameEntity.Parent.HasTag("npc_dancer")) continue;
                bool asServant = servant != null && played < servantFaces.Length;
                Agent a = asServant
                    ? Spawn(servant, point.GameEntity.GetGlobalFrame(), true, servantFaces[played], servantOutfits[played], Kind.Musician)
                    : Spawn(musician, point.GameEntity.GetGlobalFrame(), true, -1, -1, Kind.Musician);
                played++;
                try { a.UseGameObject(point, -1); }
                catch (Exception ex) { SotorLog.Warn($"Vampire house: a musician could not take his point ({ex.GetType().Name}): {ex.Message}"); }
                _band.Add(a);
                _placed.Add((a, point));
            }
            SotorLog.Info($"Vampire house: the band, {_band.Count} musician(s) ({Math.Min(played, servantFaces.Length)} of them the servants), "
                          + $"{songs.Count} song(s): {string.Join(", ", songs.Take(6).Select(s => s.StringId))}...");
        }

        internal static List<SettlementMusicData> BandSongs() =>
            MBObjectManager.Instance.GetObjectTypeList<SettlementMusicData>()
                .Where(t => t?.StringId != null && SongCultures.Any(c => t.StringId.StartsWith(c + "_", StringComparison.Ordinal)))
                .OrderBy(_ => MBRandom.RandomFloat).ToList();

        internal static Agent SpawnServantMusician(Mission mission, Team team, MatrixFrame frame, int which, bool vampire = false)
        {
            CharacterObject servant = SotorGravemootPreview.Character(ServantId);
            if (mission == null || servant == null) return null;
            int race = servant.Race;
            if (vampire)
            {
                int v = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (v > 0) race = v;
            }
            int face = which == 0 ? SweeperFace : BooksFace, outfitIndex = which == 0 ? SweeperOutfit : BooksOutfit;
            Vec2 facing = frame.rotation.f.AsVec2;
            if (facing.LengthSquared < 0.01f) facing = Vec2.Forward;
            Equipment outfit = Outfit(servant, true, outfitIndex);
            var build = new AgentBuildData(new SimpleAgentOrigin(servant))
                .Team(team)
                .InitialPosition(frame.origin + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(facing.Normalized())
                .NoHorses(true)
                .CivilianEquipment(true)
                .Controller(AgentControllerType.AI)
                .ClothingColor1(ServantColor1).ClothingColor2(ServantColor2);
            if (outfit != null) build.Equipment(outfit);
            SotorGravemootMarket.WithBody(build, ServantBody(servant.GetBodyProperties(outfit, face), face));

            int was = servant.Race;
            if (race != was) { build.Race(race); servant.Race = race; }
            Monster monster = null;
            try { monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(race, "_settlement"); } catch { }
            if (monster != null) build.Monster(monster);
            Agent agent;
            try { agent = mission.SpawnAgent(build); }
            finally { servant.Race = was; }
            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
            SotorMythicBaseMission.GiveBandActions(agent, "_musician");
            agent.FadeIn();
            return agent;
        }

        private void PlaceServants(List<(StandingPoint point, UsableMachine machine)> points)
        {
            StandingPoint sweep = SweepSpots.Select(n => Named(points, n)).FirstOrDefault(p => p != null);
            Place(sweep, ServantId, "the sweeping servant", true, SweeperFace, SweeperOutfit, true);
            Place(Named(points, BooksSpot), ServantId, "the servant at the books", true, BooksFace, BooksOutfit, true);
        }

        private const float BandEarDistance = 5f, BandMinDistance = 6f, BandMaxDistance = 60f;
        private static readonly System.Reflection.FieldInfo BandTrackField =
            typeof(MusicianGroup).GetField("_trackEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private MusicianGroup _bandGroup;
        private SoundEvent _bandTrack;

        private void TickBandSound()
        {
            if (_bandGroup == null || BandTrackField == null) return;
            try
            {
                SoundEvent track = BandTrackField.GetValue(_bandGroup) as SoundEvent;
                if (track == null)
                {
                    _bandTrack = null;
                    return;
                }
                if (!ReferenceEquals(track, _bandTrack))
                {
                    _bandTrack = track;
                    Vec3 was = track.GetEventMinMaxDistance();
                    track.SetEventMinMaxDistance(new Vec3(Math.Max(was.x, BandMinDistance), Math.Max(was.y, BandMaxDistance), was.z));
                    SotorLog.Info($"Vampire house: a new song; its falloff {was.x:0.#}-{was.y:0.#} m raised to {Math.Max(was.x, BandMinDistance):0.#}-{Math.Max(was.y, BandMaxDistance):0.#} m.");
                }
                Vec3 band = _bandGroup.GameEntity.GlobalPosition;
                Agent main = Agent.Main;
                Vec3 at = band;
                if (main != null && main.IsActive())
                {
                    Vec3 ear = main.GetEyeGlobalPosition();
                    Vec3 toBand = band - ear;
                    float far = toBand.Length;
                    if (far > BandEarDistance) at = ear + toBand * (BandEarDistance / far);
                }
                track.SetPosition(at);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: the band's sound could not be adjusted ({ex.GetType().Name}): {ex.Message}");
                _bandGroup = null;
            }
        }

        private Vec3 BandAt()
        {
            GameEntity e = Mission.Scene.FindEntityWithName(BandSpot);
            return e != null ? e.GlobalPosition : new Vec3(30.236f, 71.077f, 21.427f);
        }

        private static CharacterObject Musician()
        {
            CultureObject culture = Settlement.CurrentSettlement?.Culture;
            if (culture == null || culture.StringId == "aserai" || culture.Musician == null)
                culture = MBObjectManager.Instance.GetObject<CultureObject>("vlandia");
            return culture?.Musician;
        }

        private void KeepPlaced(float dt)
        {
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true || _fade != 0) return;
            _check += dt;
            if (_check < 1f) return;
            _check = 0f;
            foreach (var (agent, point) in _placed)
            {
                if (agent == null || !agent.IsActive()) continue;
                if (agent == _rowan && RowanAtDummy) continue;
                if (agent.CurrentlyUsedGameObject == point || point.HasUser) continue;
                Try("a spot taken again", () => SotorGravemootPreview.WalkThenSit(agent, point, _walking));
            }
            Try("the Countess's seat", LiftCountess);
        }

        private void LiftCountess()
        {
            if (_countess == null || !_countess.IsActive() || _countessSeat == null || _countess.CurrentlyUsedGameObject != _countessSeat) return;
            if (_countessSeat is AnimationPoint seat && !seat.IsArriveActionFinished) return;
            float seatZ = _countessSeat.GameEntity.GlobalPosition.z;
            Vec3 at = _countess.Position;
            if (at.z >= seatZ + CountessLift - 0.03f) return;
            _countess.TeleportToPosition(new Vec3(at.x, at.y, seatZ + CountessLift));
            if (++_lifts == 1 || _lifts % 30 == 0)
                SotorLog.Info($"Vampire house: the Countess lifted {CountessLift:0.00} m on her sofa ({_lifts} lift(s); z was {at.z:0.00}).");
        }

        private float _autoTalkRange;

        private void AutoTalk(Agent with, float after, float range = 0f)
        {
            if (with == null) return;
            _autoTalk = with;
            _autoTalkIn = after;
            _autoTalkRange = range;
        }

        private void TickAutoTalk(float dt)
        {

            if (_autoTalk == null || _fade != 0 || _spar != Spar.None || _mistDemo) return;
            _autoTalkIn -= dt;
            if (_autoTalkIn > 0f) return;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            if (_autoTalkRange > 0f && _autoTalk.IsActive() && Agent.Main != null && Agent.Main.IsActive()
                && Agent.Main.Position.Distance(_autoTalk.Position) > _autoTalkRange) return;
            Agent with = _autoTalk;
            _autoTalk = null;
            if (!with.IsActive() || Agent.Main == null || !Agent.Main.IsActive()) return;
            Try("a talk opened", () => Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(with, false));
            SotorLog.Info($"Vampire house: a talk opens with {with.Character?.StringId} (step {SotorBloodPath.Step}).");
        }

        private void EndDinner()
        {
            SotorBloodPath.SetFlag(SotorBloodPath.KDinnerOver);
            SotorBloodPath.SetStep(SotorBloodPath.NightOver);
            _dinner = false;
            SotorLog.Info("Vampire house: the night ends; you are shown out.");
            Mission mission = Mission;
            SotorNextFrame.Run(() => ShowOut(mission));
        }

        internal static void ShowOut(Mission mission)
        {
            if (mission == null || Mission.Current != mission || mission.MissionEnded) return;
            foreach (Agent agent in mission.Agents.ToList())
            {
                if (agent == null || !agent.IsActive() || agent.CurrentlyUsedGameObject == null) continue;
                try { agent.StopUsingGameObject(false); }
                catch (Exception ex) { SotorLog.Warn($"Vampire house: {agent.Character?.StringId} could not leave his seat ({ex.GetType().Name}): {ex.Message}"); }
            }
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    if (mission.MissionEnded) return;
                    mission.EndMission();
                    return;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Vampire house: showing you out failed, try {attempt} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private void RemoveAgent(Agent agent)
        {
            if (agent == null || !agent.IsActive()) return;
            _placed.RemoveAll(p => p.agent == agent);
            Try("an agent sent off", () => SotorGravemootPreview.LeaveSeatAndFade(agent, false));
        }

        private const float FadeOutTime = 0.8f, BlackTime = 1.2f, FadeInTime = 1.5f;
        private Action _inBlack, _afterFade;
        private int _fade;
        private float _fadeTimer;

        private void FadeThrough(Action inBlack, Action afterFade)
        {
            _inBlack = inBlack;
            _afterFade = afterFade;
            _fade = 1;
            _fadeTimer = 0f;
        }

        private void TickFade(float dt)
        {
            if (_fade == 0) return;
            _fadeTimer += dt;
            switch (_fade)
            {
                case 1:
                    FadeOut(FadeOutTime);
                    _fade = 2;
                    _fadeTimer = 0f;
                    break;
                case 2:
                    if (_fadeTimer < FadeOutTime + 0.1f) break;
                    Try("a step in the dark", () => _inBlack?.Invoke());
                    _fade = 3;
                    _fadeTimer = 0f;
                    break;
                case 3:
                    if (_fadeTimer < BlackTime) break;
                    FadeIn(FadeInTime);
                    _fade = 4;
                    _fadeTimer = 0f;
                    break;
                case 4:
                    if (_fadeTimer < FadeInTime * 0.5f) break;
                    _fade = 0;
                    Action after = _afterFade;
                    _inBlack = _afterFade = null;
                    Try("a step after the fade", () => after?.Invoke());
                    break;
            }
        }

        private void FadeOut(float seconds)
        {
            try
            {
#if BL13
                Mission.GetMissionBehavior<TaleWorlds.MountAndBlade.View.MissionViews.MissionCameraFadeView>()?.BeginFadeOut(seconds);
#else
                ScreenFadeController.BeginFadeOut(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Vampire house: the fade to black failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void FadeIn(float seconds)
        {
            try
            {
#if BL13
                Mission.GetMissionBehavior<TaleWorlds.MountAndBlade.View.MissionViews.MissionCameraFadeView>()?.BeginFadeIn(seconds);
#else
                ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Vampire house: the fade in failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal static void BeginMistDemo() => Current?.Try("Mist Form's demonstration", Current.MistDemo);

        private bool _mistDemo;
        private float _mistLeft = -1f;

        internal static bool SpellsOn(Mission mission) => Current != null && Current._dinner && mission != null && ReferenceEquals(Current.Mission, mission);

        private float _guestsTimer;

        private void TickGuests(float dt)
        {
            if (!_dinner) return;
            _guestsTimer -= dt;
            if (_guestsTimer > 0f) return;
            _guestsTimer = 1f;
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a == Agent.Main) continue;
                if (a.CurrentMortalityState != Agent.MortalityState.Invulnerable)
                    try { a.SetMortalityState(Agent.MortalityState.Invulnerable); } catch { }
            }
        }

        private void MistDemo()
        {
            Try("Mist Form on the wheel", () =>
            {
                var wheel = Agent.Main?.GetComponent<AbilityComponent>();
                if (wheel == null) return;
                wheel.RemoveKnown(SotorArcaneConduitHelper.AbilityId);
                if (!SotorPowers.Holds(Hero.MainHero, SotorPowers.Champion)) wheel.RemoveKnown(SotorNecromanticChampionHelper.AbilityId);
                wheel.AddKnown(SotorPowers.MistForm);
            });
            SotorLog.Info("Vampire house: Mist Form on the wheel (the dinner allows spells; no gate).");
        }

        private const float MistDemoLimit = 120f;
        private float _mistDemoTime;

        private void TickMistDemo(float dt)
        {
            if (!_mistDemo) return;
            if (!SotorBloodPath.Flag(SotorBloodPath.KMistUsed))
            {
                _mistDemoTime += dt;
                if (_mistDemoTime < MistDemoLimit) return;
                SotorLog.Warn($"Vampire house: Mist Form not cast within {MistDemoLimit:0} s of the gift; the showing counted as done so talks open again.");
                SotorBloodPath.SetFlag(SotorBloodPath.KMistUsed);
                _mistLeft = 0.01f;
            }
            if (_mistLeft < 0f) _mistLeft = SotorMythicPowers.MistDurationFor(Agent.Main) + 1.5f;
            _mistLeft -= dt;
            if (_mistLeft > 0f) return;

            if (Agent.Main != null && SotorMistFormScript.IsInMist(Agent.Main) && _mistLeft > -60f) return;
            _mistDemo = false;
            if (_spar != Spar.None) return;
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            SotorLog.Info("Vampire house: Mist Form shown; the gate closed, talks open again.");
        }

        private enum Spar { None, On, Over }
        private Spar _spar;
        private bool _sparStarting;

        internal static bool SparBansMagic(Mission mission)
        {
            SotorVampireHouse house = Current;
            return house != null && mission != null && house.Mission == mission && (house._sparStarting || house._spar != Spar.None);
        }
        private Agent _sparRowan;

        private SotorSparFury _sparFury;
        private float _sparTimer;
        private bool _playerWon;
        private readonly List<EquipmentIndex> _lentSlots = new List<EquipmentIndex>();

        private const float SparEndBeat = 2.2f;

        private const int SparWinRelation = 3, SparLossRelation = 1;
        private const string KSparRelationDay = "bp_spar_relation_day";

        internal static void GiveHitXp(Agent attacker, Agent victim, WeaponComponentData weapon, float speedBonus, float damage)
        {
            try
            {
                var me = attacker?.Character as CharacterObject;
                var them = victim?.Character as CharacterObject;
                if (me == null || !me.IsHero || them == null) return;
                float ratio = victim.HealthLimit > 0f ? Math.Min(1f, damage / victim.HealthLimit) : 0f;
                TaleWorlds.CampaignSystem.CharacterDevelopment.SkillLevelingManager.OnCombatHit(me, them, null, null, speedBonus, 0f, weapon, ratio,
                    TaleWorlds.CampaignSystem.ComponentInterfaces.CombatXpModel.MissionTypeEnum.Battle, attacker.HasMount, false, false, damage, false, false, false, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: no XP for that hit ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void GiveSparRelation(bool won)
        {
            try
            {
                Hero rowan = SotorHunterHideout.RowanAnyState;
                if (rowan == null)
                {
                    SotorHunterHideout.MeetRowan();
                    rowan = SotorHunterHideout.RowanAnyState;
                }
                if (rowan == null || !rowan.IsAlive) return;
                int today = (int)CampaignTime.Now.ToDays + 1;
                if (SotorBloodPath.Get(KSparRelationDay) == today) return;
                SotorBloodPath.Set(KSparRelationDay, today);
                TaleWorlds.CampaignSystem.Actions.ChangeRelationAction.ApplyPlayerRelation(rowan, won ? SparWinRelation : SparLossRelation, false, true);
                SotorLog.Info($"Vampire house: relation with Rowan +{(won ? SparWinRelation : SparLossRelation)} for the spar (now {rowan.GetRelationWithPlayer():0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: Rowan's relation not changed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void BeginSpar()
        {
            Agent main = Agent.Main;
            if (_spar != Spar.None || main == null || !main.IsActive() || _rowan == null || !_rowan.IsActive()) return;
            CharacterObject rowan = _rowan.Character as CharacterObject;
            if (rowan == null) return;
            _sparStarting = true;

            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            Team theirs = Mission.Teams.Attacker ?? Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF4A0E0Eu, 0xFF1A1A1Au, null, true, false, true);

            Vec3 at = _rowan.Position;
            Vec2 toPlayer = main.Position.AsVec2 - at.AsVec2;
            Vec2 face = toPlayer.LengthSquared > 0.01f ? toPlayer.Normalized() : Vec2.Forward;
            int i = _placed.FindIndex(p => p.agent == _rowan);
            StandingPoint home = i >= 0 ? _placed[i].point : null;
            RemoveAgent(_rowan);

            Formation formation = theirs.GetFormation(FormationClass.Infantry);
            formation.BeginSpawn(1, false);
            var build = new AgentBuildData(new SimpleAgentOrigin(rowan))
                .Team(theirs)
                .Formation(formation)
                .InitialPosition(at + new Vec3(0f, 0f, 0.2f))
                .InitialDirection(face)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI);
            if (!rowan.IsHero) build.BodyProperties(RowanBody(rowan));
            if (rowan.IsHero) FullHealth(rowan.HeroObject);
            _sparRowan = Mission.SpawnAgent(build);
            _sparRowan.Health = _sparRowan.HealthLimit;
            formation.EndSpawn();
            _sparRowan.SetWatchState(Agent.WatchState.Alarmed);
            formation.SetMovementOrder(MovementOrder.MovementOrderCharge);

            _sparRowan.SetAutomaticTargetSelection(false);
            _sparRowan.SetTargetAgent(main);
            _sparHome = home;

            _sparRowan.SetMortalityState(Agent.MortalityState.Mortal);
            main.SetMortalityState(Agent.MortalityState.Mortal);
            _playerFell = false;

            ProtectBystanders(true);
            LendWeapons(main);
            _sparFury = SotorSparFury.Give(_sparRowan, main, "the Elder's house");
            _spar = Spar.On;
            _sparStarting = false;
            SotorLog.Info($"Vampire house: Rowan's spar begins (his health {_sparRowan.HealthLimit:0}, yours {main.Health:0}/{main.HealthLimit:0}).");
        }

        private StandingPoint _sparHome;

        private void ProtectBystanders(bool on)
        {
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a == Agent.Main || a == _sparRowan) continue;
                try { a.SetMortalityState(on ? Agent.MortalityState.Invulnerable : Agent.MortalityState.Mortal); } catch { }
            }
        }

        private void LendWeapons(Agent main)
        {
            _lentSlots.Clear();
            Equipment battle = Hero.MainHero?.BattleEquipment;
            if (battle == null) return;
            bool armed = false;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                if (!main.Equipment[s].IsEmpty) armed = true;
            if (armed) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
            {
                EquipmentElement e = battle[s];
                if (e.IsEmpty || e.Item == null) continue;
                var weapon = new MissionWeapon(e.Item, e.ItemModifier, Hero.MainHero.ClanBanner);
                main.EquipWeaponWithNewEntity(s, ref weapon);
                _lentSlots.Add(s);
            }
            if (_lentSlots.Count > 0) SotorLog.Info($"Vampire house: your battle weapons lent for the spar ({_lentSlots.Count} slot(s)).");
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (_spar != Spar.On || affectedAgent == null || affectorAgent == null || affectorAgent == affectedAgent) return;
            if (affectedAgent != Agent.Main && affectedAgent != _sparRowan) return;

            if (affectorAgent != Agent.Main && affectorAgent != _sparRowan) return;
            if (affectorAgent == Agent.Main) GiveHitXp(affectorAgent, affectedAgent, affectorWeapon.CurrentUsageItem, blow.MovementSpeedDamageModifier, blow.InflictedDamage);
            bool knockedOut = affectedAgent.Health < 1f;
            if (knockedOut) affectedAgent.Health = 1f;
            bool knockedDown = blow.BlowFlag.HasAnyFlag(BlowFlags.KnockDown);
            if (!knockedOut && !knockedDown) return;
            _playerWon = affectedAgent == _sparRowan;
            _playerFell = knockedOut && !_playerWon;
            _spar = Spar.Over;
            _sparTimer = 0f;
            _sparFury?.End();
            SotorBloodPath.Add(SotorBloodPath.KSparred, 1);
            foreach (Agent a in new[] { Agent.Main, _sparRowan })
                if (a != null && a.IsActive()) a.SetMortalityState(Agent.MortalityState.Immortal);
            if (knockedOut) PlayAct(affectedAgent, "act_death_fall_back_heavy");
            try
            {
                _sparRowan?.Formation?.SetMovementOrder(MovementOrder.MovementOrderStop);
            }
            catch { }
            SotorLog.Info($"Vampire house: the spar is over; the player {(_playerWon ? "WON" : "LOST")} ({(knockedOut ? "knocked out" : "a knockdown")}).");
        }

        private bool _playerFell;

        private static void PlayAct(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                agent.SetActionChannel(0, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Vampire house: {action} could not be played ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickSpar(float dt)
        {

            if (_spar == Spar.On && _sparRowan != null && _sparRowan.IsActive() && Agent.Main != null && Agent.Main.IsActive()
                && _sparRowan.GetTargetAgent() != Agent.Main)
            {
                try { _sparRowan.SetTargetAgent(Agent.Main); } catch { }
            }
            if (_spar == Spar.On) _sparFury?.Tick(Mission);
            if (_spar != Spar.Over) return;
            _sparTimer += dt;
            if (_sparTimer < SparEndBeat) return;
            _spar = Spar.None;
            _sparStarting = false;
            Agent main = Agent.Main;
            CharacterObject rowan = _sparRowan?.Character as CharacterObject;
            Vec3 at = _sparRowan != null && _sparRowan.IsActive() ? _sparRowan.Position : main?.Position ?? Vec3.Zero;
            _sparFury?.End();
            _sparFury = null;
            if (_sparRowan != null && _sparRowan.IsActive()) _sparRowan.FadeOut(true, false);
            _sparRowan = null;
            if (main != null && main.IsActive())
            {
                main.Health = main.HealthLimit;
                main.SetMortalityState(Agent.MortalityState.Mortal);
                foreach (EquipmentIndex s in _lentSlots)
                    try { main.RemoveEquippedWeapon(s); } catch { }
                _lentSlots.Clear();
                try { main.SetWatchState(Agent.WatchState.Patrolling); } catch { }

                if (_playerFell) PlayAct(main, "act_stand_up_floor_1");
                _playerFell = false;
            }
            try { if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints; } catch { }
            GiveSparRelation(_playerWon);
            ProtectBystanders(false);
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            if (rowan != null && _sparHome != null)
            {
                _rowan = Place(_sparHome, rowan, "Rowan (after the spar)", false, RowanFace, -1, false);
                if (_rowan != null)
                {
                    _rowan.TeleportToPosition(at);
                    SparPlayerWon = _playerWon;
                    SparJustEnded = true;
                    AutoTalk(_rowan, 0.6f);
                }
            }
            SotorLog.Info("Vampire house: both healed after the spar.");
        }

        private void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { SotorLog.Warn($"Vampire house: {what} failed ({ex.GetType().Name}): {ex.Message}"); }
        }
    }

    [ViewCreatorModule]
    public class SotorVampireHouseViewCreator
    {
        [ViewMethod(SotorVampireHouse.MissionName)]
        public static TaleWorlds.MountAndBlade.View.MissionViews.MissionView[] OpenHouse(Mission mission)
        {
            return new TaleWorlds.MountAndBlade.View.MissionViews.MissionView[]
            {
                new SandBox.View.Missions.MissionCampaignView(),
                new SandBox.View.Missions.MissionConversationCameraView(),
                SandBox.View.SandBoxViewCreator.CreateMissionConversationView(mission),
                new SandBox.View.Missions.MissionSingleplayerViewHandler(),
                ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                ViewCreator.CreateOptionsUIHandler(),
                ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                ViewCreator.CreateMissionMainAgentEquipmentController(mission),
                ViewCreator.CreateMissionLeaveView(),
            };
        }
    }
}
