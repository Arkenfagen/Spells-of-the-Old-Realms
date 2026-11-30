using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Objects.Usables;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorServantSanctum : MissionLogic
    {
        public static SotorServantSanctum Current { get; private set; }

        public const string SweepSpot = "sp_servant_sweep", CageSpot = "sp_servant_sweep_cage";

        private static readonly Vec3 SweepAt = new Vec3(82.0f, 53.0f, -0.02f), CageAt = new Vec3(95.395f, 35.275f, -0.02f);
        private const float SweepFacing = -2.79f, CageFacing = 0.374f;

        private const float NearLich = 12f;

        public Agent Servant { get; private set; }
        public bool AtCage { get; private set; }

        public bool OpenerSaid;

        public bool ForV7 { get; private set; }

        internal bool HoldsNameForTitle => !_wasLesserLich && SotorServantCompanion.TitleDue;

        private void ShutToTalks(Agent a)
        {
            try
            {
                var talk = Mission.GetMissionBehavior<SandBox.Conversation.MissionLogics.MissionConversationLogic>();
                if (talk != null) HarmonyLib.AccessTools.FieldRefAccess<SandBox.Conversation.MissionLogics.MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents")(talk).Add(a);
            }
            catch { }
        }

        private StandingPoint _point;
        private float _check;
        private readonly Dictionary<Agent, float> _walking = new Dictionary<Agent, float>();

        public static Agent ServantAgent => Current?.Servant != null && Current.Servant.IsActive() ? Current.Servant : null;

        public static Agent LichAgent
        {
            get
            {
                Mission m = Mission.Current;
                if (m == null || Current == null) return null;
                foreach (Agent a in m.Agents)
                    if (a != null && a.IsActive() && a.Character?.StringId == SotorMentorDialogs.LichId) return a;
                return null;
            }
        }

        public static bool LichNear
        {
            get
            {
                Agent s = ServantAgent, l = LichAgent;
                return s != null && l != null && s.Position.Distance(l.Position) <= NearLich;
            }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            Current = this;

            _wasLesserLich = SotorServantCompanion.IsLesserLich;
            try
            {
                if (SotorMythicBaseMission.PreviewNow) return;
                bool resident = SotorServant.LivesInSanctum;

                Hero hero = resident ? SotorMentorHeroes.Servant(true) : SotorServant.CompanionAtBroom ? SotorServant.Find() : null;
                if (hero?.CharacterObject == null)
                {

                    if (!resident && SotorServantCompanion.SweeperDue) SpawnSweeper();
                    return;
                }

                if (resident && hero.HeroState != Hero.CharacterStates.Disabled) SotorServant.StandDown("the Sanctum visit");

                AtCage = SotorLichDialogs.BookClubVisitor != null || SotorCaliban.ServantSweepsAtCage;
                Spawn(hero, AtCage ? CageSpot : SweepSpot, AtCage ? CageAt : SweepAt, AtCage ? CageFacing : SweepFacing);
                if (Servant != null) SotorServant.MarkMet();

                _toCage = Servant != null && !AtCage && SotorCaliban.ThreeWayToday != null;
                if (!resident && Servant != null)
                {
                    ForV7 = SotorServant.V7Due(out _);
                    SotorLog.Info($"Servant: yours, at his broom this visit (party {hero.PartyBelongedTo?.StringId ?? "-"}, prisoner {hero.IsPrisoner})"
                                  + (ForV7 ? "; Mort's v7 owed: click him with Mort near." : "."));
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: he could not be placed in the Sanctum ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnRemoveBehavior()
        {
            bool roseHere = !_wasLesserLich && SotorServantCompanion.IsLesserLich;
            if (Current == this) Current = null;

            if (roseHere)
            {
                Hero hero = SotorServant.Find();
                if (hero != null) SotorServant.ApplyName(hero);
            }
            base.OnRemoveBehavior();
        }

        private void Spawn(Hero hero, string spot, Vec3 fallbackAt, float fallbackFacing)
        {
            StandingPoint point = FindPoint(spot);
            MatrixFrame frame;
            if (point != null) frame = point.GameEntity.GetGlobalFrame();
            else
            {
                GameEntity marker = null;
                try { marker = Mission.Scene.FindEntityWithTag(spot) ?? Mission.Scene.FindEntityWithName(spot); } catch { }
                if (marker != null) frame = marker.GetGlobalFrame();
                else
                {
                    SotorLog.Warn($"Servant: no {spot} in the Sanctum's scene; he stands idle at ({fallbackAt.x:0.0}, {fallbackAt.y:0.0}).");
                    frame = MatrixFrame.Identity;
                    frame.origin = fallbackAt;
                    frame.rotation.RotateAboutUp(fallbackFacing);
                }
            }
            Vec2 facing = frame.rotation.f.AsVec2;
            if (facing.LengthSquared < 0.01f) facing = new Vec2(-(float)Math.Sin(fallbackFacing), (float)Math.Cos(fallbackFacing));
            var build = new AgentBuildData(new SimpleAgentOrigin(hero.CharacterObject))
                .Team(Mission.PlayerTeam)
                .InitialPosition(frame.origin + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(facing.Normalized())
                .NoHorses(true)
                .CivilianEquipment(true)
                .Controller(AgentControllerType.AI);
            try
            {
                Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(hero.CharacterObject.Race, "_settlement");
                if (monster != null) build.Monster(monster);
            }
            catch { }
            Agent agent = Mission.SpawnAgent(build);

            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); }
            catch (Exception ex) { SotorLog.Warn($"Servant: his navigator failed ({ex.GetType().Name}): {ex.Message}"); }
            SotorMythicBaseMission.GiveBandActions(agent, "_villager");
            agent.FadeIn();
            Servant = agent;
            _point = point;
            if (point != null)
            {
                try { agent.UseGameObject(point, -1); }
                catch (Exception ex) { SotorLog.Warn($"Servant: he could not take {spot} ({ex.GetType().Name}): {ex.Message}"); }
            }
            SotorLog.Info($"Servant: '{hero.Name}' {(point != null ? "sweeps at" : "stands at")} {spot} ({frame.origin.x:0.0}, {frame.origin.y:0.0}).");
        }

        public const string SweeperTroop = "sotor_skeleton", WraithTroop = "sotor_servant_wraith", CairnWraithTroop = "sotor_cairn_wraith";
        public Agent Sweeper { get; private set; }
        public bool SweeperIsWraith { get; private set; }

        public static Agent WraithAgent => Current != null && Current.SweeperIsWraith && Current.Sweeper != null && Current.Sweeper.IsActive() ? Current.Sweeper : null;

        private StandingPoint _sweeperPoint;
        private bool _wraithDrifts;

        private void SpawnSweeper()
        {
            bool wraith = SotorServantInterlude.Ending == SotorServantInterlude.EndAltar;
            StandingPoint point = FindPoint(SweepSpot);
            MatrixFrame frame;
            if (point != null) frame = point.GameEntity.GetGlobalFrame();
            else
            {
                frame = MatrixFrame.Identity;
                frame.origin = SweepAt;
                frame.rotation.RotateAboutUp(SweepFacing);
            }
            Vec2 facing = frame.rotation.f.AsVec2.LengthSquared > 0.01f ? frame.rotation.f.AsVec2.Normalized()
                : new Vec2(-(float)Math.Sin(SweepFacing), (float)Math.Cos(SweepFacing));
            Agent a = SpawnSweeperAt(wraith, frame.origin, facing);
            if (a == null) return;
            if (point != null)
            {
                try { a.UseGameObject(point, -1); }
                catch (Exception ex) { SotorLog.Warn($"Servant: the sweeper could not take {SweepSpot} ({ex.GetType().Name}): {ex.Message}"); }
            }
            SotorLog.Info($"Servant: {(wraith ? "his Cairn Wraith" : "a plain skeleton")} sweeps at his broom ({SweepSpot}, {frame.origin.x:0.0}, {frame.origin.y:0.0}); he is gone from it.");
        }

        private Agent SpawnSweeperAt(bool wraith, Vec3 at, Vec2 facing)
        {
            try
            {
                string id = wraith ? WraithTroop : SweeperTroop;
                CharacterObject who = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(id);

                if (who == null && wraith) who = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(CairnWraithTroop);
                if (who == null)
                {
                    SotorLog.Warn($"Servant: no {id} for the sweeper.");
                    return null;
                }
                var build = new AgentBuildData(new SimpleAgentOrigin(who))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(facing)
                    .NoHorses(true)
                    .Controller(AgentControllerType.AI);
                if (wraith)
                {

                    Equipment eq = (who.FirstBattleEquipment ?? new Equipment()).Clone(false);
                    for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++) eq[i] = default(EquipmentElement);
                    build.Equipment(eq);
                }
                else build.CivilianEquipment(true);
                try
                {
                    Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, "_settlement");
                    if (monster != null) build.Monster(monster);
                }
                catch { }
                Agent a = Mission.SpawnAgent(build);
                if (a == null) return null;
                try { a.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
                SotorMythicBaseMission.GiveBandActions(a, "_villager");
                a.FadeIn();
                if (wraith)
                {
                    a.SetMortalityState(Agent.MortalityState.Invulnerable);
                    try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                }
                else ShutToTalks(a);
                Sweeper = a;
                SweeperIsWraith = wraith;
                return a;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: the sweeper could not be placed ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        internal void RaiseWraith(Vec3 at, Vec2 face)
        {
            if (Sweeper != null && Sweeper.IsActive()) return;
            Agent a = SpawnSweeperAt(true, at, face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward);
            SotorLog.Info($"Servant: his Cairn Wraith rises where he lay ({at.x:0.0}, {at.y:0.0}){(a == null ? ": NOT made" : "")}.");
        }

        internal void WraithToBroom()
        {
            if (!SweeperIsWraith || Sweeper == null || !Sweeper.IsActive()) return;
            _sweeperPoint = FindPoint(SweepSpot);
            _wraithDrifts = _sweeperPoint != null;
            SotorLog.Info(_wraithDrifts ? "Servant: his Cairn Wraith drifts over to his broom." : $"Servant: no {SweepSpot} for his Cairn Wraith; it floats where it is.");
        }

        private float _wraithCheck;

        private void TickWraith(float dt)
        {
            if (!_wraithDrifts || Sweeper == null || !Sweeper.IsActive() || _sweeperPoint == null) return;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            _wraithCheck += dt;
            if (_wraithCheck < 1f) return;
            _wraithCheck = 0f;
            try
            {
                if (Sweeper.CurrentlyUsedGameObject == _sweeperPoint)
                {
                    _wraithDrifts = false;
                    SotorLog.Info("Servant: his Cairn Wraith sweeps at his broom.");
                    return;
                }
                if (_sweeperPoint.HasUser) return;
                SotorGravemootPreview.WalkThenSit(Sweeper, _sweeperPoint, _walking);
            }
            catch (Exception ex)
            {
                _wraithDrifts = false;
                SotorLog.Warn($"Servant: his Cairn Wraith's drift to the broom failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private StandingPoint FindPoint(string name)
        {
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (machine?.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                bool machineNamed = HasName(machine.GameEntity, name);
                foreach (StandingPoint p in machine.StandingPoints)
                {
                    if (p == null) continue;
                    if (machineNamed || HasName(p.GameEntity, name)) return p;
                }
            }
            return null;
        }

        private static bool HasName(WeakGameEntity e, string name)
        {
            for (int depth = 0; depth < 8 && e.IsValid; depth++)
            {
                if (e.Name == name) return true;
                e = e.Parent;
            }
            return false;
        }

        private bool _held;

        internal void Hold(bool on)
        {
            _held = on;
            if (on) _walking.Clear();
        }

        internal void Replace(Agent risen)
        {
            Servant = risen;
            _point = null;
            _held = true;
        }

        internal void ReleaseToBroom(string why)
        {
            if (Servant == null || !Servant.IsActive()) return;
            StandingPoint point = FindPoint(SweepSpot);
            if (point == null)
            {
                SotorLog.Warn($"Servant: no {SweepSpot} to go back to ({why}); he stays where he is.");
                return;
            }
            try
            {
                if (Servant.CurrentlyUsedGameObject == point) return;
                if (Servant.CurrentlyUsedGameObject != null) Servant.StopUsingGameObject(true);
                Servant.DisableScriptedMovement();
                Servant.TeleportToPosition(point.GameEntity.GlobalPosition + new Vec3(0f, 0f, 0.3f));

                SotorMythicBaseMission.GiveBandActions(Servant, "_villager");
                _point = point;
                _held = false;
                _walking.Clear();
                _check = 1f;
                SotorLog.Info($"Servant: set down by his broom ({why}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: he could not be set down by his broom ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        internal void BackToBroom(string why)
        {
            Hero hero = SotorServant.Find();
            if (hero?.CharacterObject == null || !hero.IsAlive) return;
            try
            {
                Spawn(hero, SweepSpot, SweepAt, SweepFacing);
                AtCage = false;
                _held = false;
                _walking.Clear();
                SotorLog.Info($"Servant: back at his broom ({why}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: he could not be put back at his broom ({why}; {ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _toCage;

        private void SendToCage()
        {
            _toCage = false;
            StandingPoint cage = FindPoint(CageSpot);
            if (cage == null)
            {
                SotorCaliban.CancelThreeWay("no " + CageSpot + " in the scene for the servant");
                return;
            }
            try { if (Servant.CurrentlyUsedGameObject != null) Servant.StopUsingGameObject(true); }
            catch (Exception ex) { SotorLog.Warn($"Servant: he could not put his broom down ({ex.GetType().Name}): {ex.Message}"); }
            _point = cage;
            AtCage = true;
            _check = 1f;
            SotorLog.Info($"Servant: he walks over to the cage ({CageSpot}) for today's three way with Caliban.");
        }

        private const float TitleAfter = 1.2f;
        private bool _wasLesserLich, _titleTried;
        private float _titleWait;

        private void TickTitle(float dt)
        {
            if (_titleTried || _wasLesserLich || SotorMythicBaseMission.PreviewNow || !SotorServantCompanion.TitleDue) return;
            Agent servant = ServantAgent, lich = LichAgent;
            if (servant == null || lich == null || Agent.Main == null || !Agent.Main.IsActive() || SotorServantTrial.HoldsTheRoom
                || Campaign.Current?.ConversationManager?.IsConversationInProgress == true)
            {
                _titleWait = 0f;
                return;
            }
            _titleWait += dt;
            if (_titleWait < TitleAfter) return;
            _titleTried = true;
            try
            {
                var talk = Mission.GetMissionBehavior<SandBox.Conversation.MissionLogics.MissionConversationLogic>();
                if (talk == null)
                {
                    SotorLog.Warn("Servant: no conversation logic for his title; it waits for a click.");
                    return;
                }
                talk.StartConversation(servant, false);
                SotorLog.Info("Servant: his title's talk opened by itself after his rite.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: his title's talk could not open ({ex.GetType().Name}): {ex.Message}; it waits for a click.");
            }
        }

        public override void OnMissionTick(float dt)
        {
            TickTitle(dt);
            TickWraith(dt);
            if (Servant == null || _point == null || !Servant.IsActive() || _held) return;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            if (_toCage && Mission.CurrentTime > 1f) SendToCage();
            _check += dt;
            if (_check < 1f) return;
            _check = 0f;
            try
            {
                if (Servant.CurrentlyUsedGameObject == _point || _point.HasUser) return;
                SotorGravemootPreview.WalkThenSit(Servant, _point, _walking);
            }
            catch (Exception ex)
            {
                _point = null;
                SotorLog.Warn($"Servant: his walk back to his broom failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
