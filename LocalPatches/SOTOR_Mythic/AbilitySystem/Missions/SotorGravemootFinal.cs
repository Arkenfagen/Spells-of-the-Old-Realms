using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootFinal : SotorGravemootRound
    {
        protected override string Name => "final";

        private const int EntrantCount = 2;
        private const string TrollId = "sotor_troll";
        private const string StaffId = "bo_staff", SlingId = "sling_wool", StonesId = "sling_stoneammo";
        private const string FireBallsId = Items.SotorFireBallsItem.SlingId;

        internal enum Rocks { Neb, You }
        internal static Rocks? ForceRocks;

        internal static bool TryRocks(string word, out Rocks rocks)
        {
            bool yours = string.Equals(word, "rocks", StringComparison.OrdinalIgnoreCase);
            rocks = yours ? Rocks.You : Rocks.Neb;
            return yours;
        }

        private const string GateTag = "gravemoot_troll_gate";
        private static readonly Vec2 TrollStart = new Vec2(387.2f, 462.5f), TrollFacing = new Vec2(0f, -1f);
        private const float LineY = 446f, LineX0 = 379f, LineX1 = 394f;
        private static readonly Vec2 LineFacing = new Vec2(0f, 1f);

        private static readonly Vec2 BashSpot = new Vec2(387.0f, 459.0f);
        private const float ArriveWithin = 0.8f, ApproachLimit = 8f, SwingEvery = 2.2f, SwingLands = 0.5f, BlowFallback = 0.9f;
        private const int GateBlows = 3;
        private const float GateFallback = 25f;
        private static readonly string[] GateSwings = { "act_release_slashright_2h_troll", "act_release_slashleft_2h_troll" };

        private Team _contestants, _trollTeam;
        private Agent _troll;
        private GameEntity _gate;
        private DestructableComponent _gateBody;
        private bool _brokeOut, _bashing, _blowPending, _swingLogged;
        private float _sinceHorn, _swingIn, _blowIn;
        private int _swings, _blows;
        private ActionIndexCache _swingAction = ActionIndexCache.act_none;
        private Group _lastDown = Group.Other;
        private bool _nebDownSaid;

        private Agent _soulBlowBy;
        private bool _soulPending, _soulFalling;
        protected override bool CallsNebbyFalls => false;

        protected override bool GoesBackUp => false;

        protected override bool HasTrollGate => true;

        private const float RoundLimit = 600f;
        private float _time;

        protected override void Tick(float dt)
        {
            _time += dt;
            _sinceHorn += dt;
            if (_soulPending) Try("the shared soul", TheOthersFall);
            if (!_brokeOut)
            {
                if (_gateBody == null || _gateBody.IsDestroyed) BreakOut("the gate is down");
                else
                {
                    Try("the troll at the gate", () => BashTheGate(dt));
                    if (!_brokeOut && !_gateBody.IsDestroyed && _sinceHorn > GateFallback) Try("the gate's fall", ForceTheGate);
                }
            }
            else Try("the tunnel", () => KeepOutOfTheTunnel(dt));
            if (_time < RoundLimit) return;
            var standing = Standing.Where(c => c.Value != Group.Player || c.Key == Agent.Main).ToList();
            Group last = standing.Count > 0 ? standing[MBRandom.RandomInt(standing.Count)].Value : _lastDown;
            Last(last, "out of time");
        }

        private void BashTheGate(float dt)
        {
            if (_troll == null || !_troll.IsActive()) return;
            if (!_bashing)
            {
                float d = _troll.Position.AsVec2.Distance(BashSpot);
                if (d > ArriveWithin && _sinceHorn < ApproachLimit) return;
                _bashing = true;
                _troll.SetIsAIPaused(true);
                _swingIn = 0f;
                SotorLog.Info($"Gravemoot final: the troll at the gate ({d:0.0} m from its spot, {_sinceHorn:0.0} s after the horn); it bashes.");
            }
            if (_blowPending)
            {
                _blowIn -= dt;
                bool halfway = _troll.GetCurrentAction(1) == _swingAction && _troll.GetCurrentActionProgress(1) > SwingLands;
                if (halfway || _blowIn <= 0f)
                {
                    _blowPending = false;
                    HitTheGate();
                    if (_gateBody.IsDestroyed) return;
                }
            }
            _swingIn -= dt;
            if (_swingIn > 0f) return;
            _swingIn = SwingEvery;
            string name = GateSwings[_swings++ % GateSwings.Length];
            _swingAction = ActionIndexCache.Create(name);
            bool played = _swingAction.Index != ActionIndexCache.act_none.Index
                          && _troll.SetActionChannel(1, _swingAction, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            _blowPending = true;
            _blowIn = BlowFallback;
            if (_swingLogged) return;
            _swingLogged = true;
            SotorLog.Info($"Gravemoot final: the troll's first swing at the gate ({name}: {(played ? "playing" : "NOT played, the blows land on time alone")}).");
        }

        private void HitTheGate()
        {
            MissionWeapon club = _troll.WieldedWeapon;
            int damage = (int)(_gateBody.MaxHitPoint / GateBlows) + 1;
            Vec3 at = _gate.GlobalPosition + Vec3.Up * 1.2f;
            _gateBody.TriggerOnHit(_troll, damage, at, new Vec3(TrollFacing.x, TrollFacing.y, 0f), in club, -1, null);
            _blows++;
            SotorLog.Info($"Gravemoot final: the troll's blow {_blows} on the gate ({damage}): {(_gateBody.IsDestroyed ? "it breaks" : $"{_gateBody.HitPoint:0} left")}.");
        }

        private const float TunnelMouthY = 455.6f, TunnelX0 = 383.8f, TunnelX1 = 389.4f, TunnelOutY = 453.5f, TunnelCheckEvery = 0.5f;
        private static readonly Vec2 OutOfTheTunnel = new Vec2(387.0f, 451.0f);
        private float _tunnelIn;
        private bool _herding;

        private void KeepOutOfTheTunnel(float dt)
        {
            _tunnelIn -= dt;
            if (_tunnelIn > 0f || _troll == null || !_troll.IsActive()) return;
            _tunnelIn = TunnelCheckEvery;
            Vec3 at = _troll.Position;
            bool inside = at.y > TunnelMouthY && at.x > TunnelX0 && at.x < TunnelX1;
            if (inside && !_herding)
            {
                _herding = true;
                Vec3 spot = new Vec3(OutOfTheTunnel.x, OutOfTheTunnel.y, 0f);
                spot.z = Mission.Scene.GetGroundHeightAtPosition(spot);
                WorldPosition to = new WorldPosition(Mission.Scene, UIntPtr.Zero, spot, false);
                _troll.SetScriptedPosition(ref to, false, Agent.AIScriptedFrameFlags.NeverSlowDown | Agent.AIScriptedFrameFlags.NoAttack);
                SotorLog.Info($"Gravemoot final: the troll back in the tunnel at ({at.x:0.0}, {at.y:0.0}); walked out.");
            }
            else if (_herding && at.y < TunnelOutY)
            {
                _herding = false;
                _troll.DisableScriptedMovement();
            }
        }

        private void ForceTheGate()
        {
            if (_troll == null || !_troll.IsActive() || _gate == null) return;
            MissionWeapon club = _troll.WieldedWeapon;
            _gateBody.TriggerOnHit(_troll, (int)_gateBody.HitPoint + 1, _gate.GlobalPosition, new Vec3(TrollFacing.x, TrollFacing.y, 0f), in club, -1, null);
            SotorLog.Info($"Gravemoot final: the gate held {GateFallback:0} s; broken for the troll.");
        }

        private void BreakOut(string why)
        {
            _brokeOut = true;
            if (_troll != null && _troll.IsActive())
            {
                if (_bashing) _troll.SetIsAIPaused(false);
                _troll.DisableScriptedMovement();
            }
            _trollTeam.GetFormation(FormationClass.Infantry).SetMovementOrder(MovementOrder.MovementOrderCharge);
            _contestants.GetFormation(FormationClass.Infantry).SetMovementOrder(MovementOrder.MovementOrderCharge);
            SotorLog.Info($"Gravemoot final: {why} after {_sinceHorn:0.0} s; the troll charges out.");
        }

        private const int FinalThrowing = 50;
        private readonly System.Collections.Generic.Dictionary<CharacterObject, int> _throwingWas = new System.Collections.Generic.Dictionary<CharacterObject, int>();

        private void ThrowingLow(CharacterObject who)
        {
            try
            {
                if (who == null) return;
                SkillObject throwing = DefaultSkills.Throwing;
                if (who.IsHero && who.HeroObject != null)
                {
                    Hero hero = who.HeroObject;
                    int was = hero.GetSkillValue(throwing);
                    if (was > FinalThrowing) hero.SetSkillValue(throwing, FinalThrowing);
                    int dropped = CampaignBehaviors.SotorMentorHeroes.DropPerksAbove(hero, throwing);
                    SotorLog.Info($"Gravemoot final: {who.StringId}'s throwing {was} -> {hero.GetSkillValue(throwing)}, {dropped} throwing perk(s) dropped.");
                    return;
                }
                if (_throwingWas.ContainsKey(who)) return;
                var skills = who.GetDefaultCharacterSkills()?.Skills;
                if (skills == null) return;
                int before = skills.GetPropertyValue(throwing);
                if (before <= FinalThrowing) return;
                _throwingWas[who] = before;
                skills.SetPropertyValue(throwing, FinalThrowing);
                SotorLog.Info($"Gravemoot final: {who.StringId}'s throwing {before} -> {who.GetSkillValue(throwing)} for the round.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot final: {who?.StringId}'s throwing could not be lowered ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void ThrowingBack()
        {
            foreach (var kv in _throwingWas)
            {
                try { kv.Key.GetDefaultCharacterSkills()?.Skills?.SetPropertyValue(DefaultSkills.Throwing, kv.Value); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot final: {kv.Key?.StringId}'s throwing not put back ({ex.GetType().Name}): {ex.Message}"); }
            }
            if (_throwingWas.Count > 0) SotorLog.Info($"Gravemoot final: {_throwingWas.Count} troop(s)' throwing put back.");
            _throwingWas.Clear();
        }

        protected override void OnEndMission()
        {
            ThrowingBack();
            base.OnEndMission();
        }

        protected override void Setup()
        {
            _contestants = AddTeam(BattleSideEnum.Defender, 0);
            _trollTeam = AddTeam(BattleSideEnum.Attacker, 1);
            Mission.PlayerTeam = _contestants;

            var roster = Roster(EntrantCount);
            int brawlers = 0, slingers = 0;
            SotorGravemootTournament host = SotorGravemootTournament.Current;
            Rocks rocks = ForceRocks ?? host?.RocksWith ?? Rocks.Neb;
            ForceRocks = null;
            if (host != null) host.RocksWith = rocks;
            SotorLog.Info($"Gravemoot final: Nebby's magic rocks with {rocks}.");
            for (int i = 0; i < roster.Count; i++)
            {
                var (who, group) = roster[i];
                float x = roster.Count > 1 ? LineX0 + i * (LineX1 - LineX0) / (roster.Count - 1) : (LineX0 + LineX1) / 2f;
                float y = LineY;
                Equipment eq = OwnArmor(who);
                ClearWeapons(eq);
                ClearHorse(eq);
                Give(eq, EquipmentIndex.Weapon0, StaffId);

                bool withRocks = rocks == Rocks.You && group == Group.Player || rocks == Rocks.Neb && group == Group.NebThree;

                bool brawler = group != Group.Player && !withRocks && (group == Group.VashChampion || i % 2 == 1);
                if (!brawler)
                {
                    string stones = withRocks ? FireBallsId : StonesId;
                    Give(eq, EquipmentIndex.Weapon1, SlingId);
                    Give(eq, EquipmentIndex.Weapon2, stones);
                    Give(eq, EquipmentIndex.Weapon3, stones);
                }
                if (group != Group.Player)
                {
                    if (brawler) brawlers++;
                    else slingers++;
                    ThrowingLow(who);
                }
                Spawn(who, group, _contestants, _contestants.GetFormation(FormationClass.Infantry), OnSand(new Vec2(x, y)), LineFacing, eq, false);
            }
            Formation line = _contestants.GetFormation(FormationClass.Infantry);
            line.SetMovementOrder(MovementOrder.MovementOrderStop);
            line.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(LineFacing));

            _gate = Mission.Scene.FindEntityWithTag(GateTag);
            _gateBody = _gate?.GetFirstScriptOfType<DestructableComponent>();
            if (_gateBody != null && !_gateBody.IsDestroyed && _gateBody.HitPoint > _gateBody.MaxHitPoint) _gateBody.HitPoint = _gateBody.MaxHitPoint;

            _gate?.GetFirstScriptOfType<CastleGate>()?.SetUsableTeam(_trollTeam);

            CharacterObject troll = Get(TrollId);
            if (troll == null)
            {

                SotorLog.Warn("Gravemoot final: the sotor_troll troop did not load; no giant.");
                Last(Group.Other, "no giant");
                return;
            }

            Vec3 start = new Vec3(TrollStart.x, TrollStart.y, 0f);
            start.z = Mission.Scene.GetGroundHeightAtPosition(start) + 0.1f;
            Formation trollFormation = _trollTeam.GetFormation(FormationClass.Infantry);
            trollFormation.BeginSpawn(1, false);
            _troll = Mission.SpawnAgent(new AgentBuildData(new TaleWorlds.CampaignSystem.AgentOrigins.SimpleAgentOrigin(troll))
                .Team(_trollTeam)
                .Formation(trollFormation)
                .InitialPosition(start)
                .InitialDirection(TrollFacing)
                .NoHorses(true)
                .Controller(AgentControllerType.AI));
            trollFormation.EndSpawn();
            _troll.FadeIn();
            _troll.SetWatchState(Agent.WatchState.Alarmed);
            AbilitySystem.SotorTroll.Prepare(_troll);
            bool gated = _gate != null && _gateBody != null && !_gateBody.IsDestroyed;
            if (gated)
            {

                trollFormation.SetMovementOrder(MovementOrder.MovementOrderStop);
                Vec3 spot = new Vec3(BashSpot.x, BashSpot.y, 0f);
                spot.z = Mission.Scene.GetGroundHeightAtPosition(spot);
                WorldPosition to = new WorldPosition(Mission.Scene, UIntPtr.Zero, spot, false);
                _troll.SetScriptedPositionAndDirection(ref to, TrollFacing.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
            }
            else BreakOut(_gate == null ? "no gate in the scene" : "the gate was broken already");
            SotorLog.Info($"Gravemoot final: the giant ({_troll.Monster?.StringId}, health {_troll.Health:0}, scale {_troll.AgentScale:0.00}) "
                          + $"{(gated ? $"behind the gate ({_gateBody.HitPoint:0} hit points)" : "out on the sand")}, against {Contestants.Count} "
                          + $"in a line before the VIP box ({brawlers} with the staff alone, {slingers} with the sling too, and you).");
        }

        protected override string ReadyLine => null;

        protected override void OnGo()
        {
            _sinceHorn = 0f;
            Announce("sotor_gmr_final_release");
        }

        protected override void OnFallen(Agent fallen, Agent by, AgentState state)
        {
            if (fallen == _troll)
            {
                Group? slayer = GroupOf(by);
                if (slayer == Group.Player)
                    Try("the giant's weapon", () =>
                    {
                        if (SotorGravemootTournament.Current != null) SotorGravemootTournament.Current.GiantWeaponYours = GiantsWeapon();
                    });
                string line = slayer == Group.Player ? "sotor_gmr_final_slain_you" : slayer == Group.NebThree ? "sotor_gmr_final_slain_neb"
                    : slayer == Group.VashChampion ? "sotor_gmr_final_slain_vash" : "sotor_gmr_final_slain_other";
                Finish(line, $"the giant is slain by {(slayer.HasValue ? slayer.Value.ToString() : "no one")}");
                return;
            }
            if (!Contestants.TryGetValue(fallen, out Group group)) return;
            _lastDown = group;
            bool nebsUp = Standing.Any(c => c.Key != fallen && c.Value == Group.NebThree);
            if (group == Group.NebThree && nebsUp && !_soulFalling && !_soulPending)
            {
                _soulPending = true;
                _soulBlowBy = by;
                return;
            }
            if (group == Group.NebThree && !_nebDownSaid && !nebsUp)
            {
                _nebDownSaid = true;
                Announce("sotor_gmr_final_neb_down");
            }
            if (!Standing.Any(c => c.Key != fallen)) Last(_lastDown, "the giant has run out of opponents");
        }

        private void TheOthersFall()
        {
            _soulPending = false;
            var others = Standing.Where(c => c.Value == Group.NebThree).Select(c => c.Key).ToList();
            SotorLog.Info($"Gravemoot final: one of Nebby's three is down; the other {others.Count} drop with him (one soul).");
            _soulFalling = true;
            try
            {
                foreach (Agent neb in others)
                {
                    if (Over || !neb.IsActive()) continue;
                    var blow = new Blow(_soulBlowBy != null && _soulBlowBy.IsActive() ? _soulBlowBy.Index : neb.Index)
                    {
                        DamageType = DamageTypes.Blunt,
                        BaseMagnitude = 10000f,
                        InflictedDamage = 10000,
                        GlobalPosition = neb.Position,
                        DamagedPercentage = 1f,
                    };
                    neb.Die(blow, Agent.KillInfo.Invalid);
                }
            }
            finally
            {
                _soulFalling = false;
            }
        }

        private void Last(Group last, string why)
        {
            string line = last == Group.Player ? "sotor_gmr_final_last_you" : last == Group.NebThree ? "sotor_gmr_final_last_neb"
                : last == Group.VashChampion ? "sotor_gmr_final_last_vash" : "sotor_gmr_final_last_other";
            Finish(line, $"{why}; the last was {last}");
        }

        protected override void DecideOnSkip()
        {
            var standing = Standing.Where(c => c.Value != Group.Player).ToList();
            Group last = standing.Count > 0 ? standing[MBRandom.RandomInt(standing.Count)].Value : _lastDown;
            Last(last, "skipped");
        }

        private string GiantsWeapon()
        {
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                EquipmentElement weapon = _troll.SpawnEquipment[slot];
                if (weapon.IsEmpty) continue;

                ItemObject item = AbilitySystem.SotorTroll.HumanCopy(weapon.Item) ?? weapon.Item;
                SotorLog.Info($"Gravemoot final: the giant's {item?.StringId} is yours, the Arena Master to hand it over.");
                return item?.StringId;
            }
            return null;
        }
    }
}
