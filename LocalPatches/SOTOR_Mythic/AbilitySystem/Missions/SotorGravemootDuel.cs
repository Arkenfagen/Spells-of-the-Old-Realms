using System.Collections.Generic;
using System.Linq;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootDuel : SotorGravemootRound
    {
        protected override string Name => "magic duel";
        protected override bool AllowsMagic => true;

        private const int MaxTeams = 8;
        private const string WraithLore = SotorLores.LoreOfDeath;

        private static readonly (string Id, string Lore)[] Wizards =
        {
            ("sotor_gravemoot_wizard_fire", SotorLores.LoreOfFire),
            ("sotor_gravemoot_wizard_heavens", SotorLores.LoreOfHeavens),
            ("sotor_gravemoot_wizard_light", SotorLores.LoreOfLight),
            ("sotor_gravemoot_wizard_metal", SotorLores.LoreOfMetal),
            ("sotor_gravemoot_wizard_life", SotorLores.LoreOfLife),
            ("sotor_gravemoot_wizard_beasts", SotorLores.LoreOfBeasts),
            ("sotor_gravemoot_wizard_necromancy", SotorLores.LoreOfNecromancy),
        };

        private const SpellCastingLevel WizardLevel = SpellCastingLevel.Master, WraithLevel = SpellCastingLevel.Master;

        private const float SpellDamage = 0.5f, RestAfterCast = 5f, FirstCastMin = 1.5f, FirstCastMax = 6f;

        private const string FireBallsId = Items.SotorFireBallsItem.SlingId, SlingId = "sling_wool";

        private const float RingX = 38f, RingY = 13f, NebSpacing = 1.3f;

        private const string DomePrefab = "ethereal_dome_large";
        private const float DomeRadius = 1.5f, DomeHalfX = 60f, DomeHalfY = 22f, DomeHalfZ = 16f;

        private const float DomeMinAlpha = 0.03f, DomeMaxAlpha = 0.15f, DomePulse = 6f;

        private const float TorchDelay = 0.5f;
        private readonly Dictionary<Agent, SotorBeltTorch> _torches = new Dictionary<Agent, SotorBeltTorch>();
        private float _torchesIn = -1f;

        internal static bool ForceVashHerself;
        private const string VashLadyId = CampaignBehaviors.SotorMentorHeroes.VeiledLichId;

        private const string VashLore = SotorLores.LoreOfNecromancy, VashBolt = "DeathSpasm", VashSkull = "ScreamingSkull",
            VashThunder = "Thunderbolt", VashChain = "ChainLightning", VashSecondLore = SotorLores.LoreOfDeath;
        private static readonly string[] VashSecondLoreBut = { "SpiritLeech", "PurpleSun" };

        private static string[] VashExtras()
        {
            var extras = new List<string> { SotorMythicPowers.BlastOfAgonyId, SotorNecromanticChampionHelper.AbilityId, VashBolt, VashSkull, VashThunder, VashChain };
            foreach (var template in AbilityFactory.GetTemplatesByLore(VashSecondLore))
                if (template?.StringID != null && template.SpellTier <= 4
                    && (template.AbilityEffectType != AbilityEffectType.Hex || DuelHexesKept.Contains(template.StringID))
                    && !VashSecondLoreBut.Contains(template.StringID))
                    extras.Add(template.StringID);
            return extras.ToArray();
        }

        private const bool DuelNoHexes = true;
        private static readonly string[] DuelHexesKept = { "FateOfBjuna" };
        private const SpellCastingLevel VashLevel = SpellCastingLevel.Master;
        private const float VashDecideEvery = 2f;
        private const string VashVeilId = "sotor_vash_lace_veil";

        private const float VashSpellDamage = 0.5f;

        private const float VashWindsPerSecond = 3f;
        private float _vashWindsIn = 1f;

        private const float VashWinds = SotorSpellcraftHelper.BaseMaxWinds + SotorSpellcraftHelper.MaxWindsPerSpellcraftPoint * 666f;
        private bool _herself;
        private Agent _vashAgent, _boxVash;

        private readonly Dictionary<Agent, Team> _teamOf = new Dictionary<Agent, Team>();
        private readonly Dictionary<Team, Group> _groupOf = new Dictionary<Team, Group>();
        private readonly HashSet<Team> _out = new HashSet<Team>();
        private readonly Queue<Team> _toCrumble = new Queue<Team>();
        private bool _crumbleAll;
        private GameEntity _dome;
        private float _domeTime;

        public override void AfterStart()
        {
            base.AfterStart();

            SotorApprenticeCaster.Clear();
            SotorApprenticeWinds.Clear();
            Mission.OnItemPickUp += OnItemPickUp;
        }

        public override void OnRemoveBehavior()
        {
            Mission.OnItemPickUp -= OnItemPickUp;
            base.OnRemoveBehavior();
        }

        private readonly HashSet<Agent> _tookFireBalls = new HashSet<Agent>();

        private void OnItemPickUp(Agent agent, SpawnedItemEntity item)
        {
            if (agent == null || agent == Agent.Main || !Items.SotorFireBallsItem.IsId(item?.WeaponCopy.Item?.StringId)) return;
            if (Contestants.TryGetValue(agent, out Group g) && g == Group.NebThree) return;
            _tookFireBalls.Add(agent);
        }

        private void DropTakenFireBalls()
        {
            foreach (Agent agent in _tookFireBalls)
            {
                if (agent == null || !agent.IsActive()) continue;
                for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                {
                    if (!Items.SotorFireBallsItem.IsId(agent.Equipment[slot].Item?.StringId)) continue;
                    Try("a taken Fire Ball", () => agent.RemoveEquippedWeapon(slot));
                    SotorLog.Info($"Gravemoot duel: {agent.Character?.StringId} picked up Fire Balls; put back down.");
                }
            }
            _tookFireBalls.Clear();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            SotorApprenticeCaster.Clear();
            SotorApprenticeWinds.Clear();
            EndTheBarriers();
        }

        protected override void OnArmed()
        {
            SotorApprenticeCaster.Clear();
            SotorApprenticeWinds.Clear();
        }

        private sealed class Entry
        {
            public CharacterObject Who;
            public Group Group;
            public string Lore;
            public SpellCastingLevel Level;
            public Equipment Outfit;
            public int Count = 1;

            public List<CharacterObject> Each;

            public string[] Extra;
            public bool LichWay;
        }

        protected override void Setup()
        {
            var entries = new List<Entry>();
            entries.Add(new Entry { Who = CharacterObject.PlayerCharacter, Group = Group.Player, Outfit = OwnArmor(CharacterObject.PlayerCharacter) });
            var roster = Roster(0);
            List<CharacterObject> nebs = roster.Where(r => r.Group == Group.NebThree).Select(r => r.Who).ToList();
            CharacterObject neb = nebs.FirstOrDefault();
            CharacterObject vash = roster.Where(r => r.Group == Group.VashChampion).Select(r => r.Who).FirstOrDefault();
            CharacterObject wraith = roster.Where(r => r.Group == Group.WraithChampion).Select(r => r.Who).FirstOrDefault();
            if (neb != null) entries.Add(new Entry { Who = neb, Each = nebs, Group = Group.NebThree, Outfit = FireBalls(neb), Count = nebs.Count });

            bool forced = ForceVashHerself;
            ForceVashHerself = false;

            CharacterObject lady = (Host != null && Host.VashLostJoust) || forced ? Lady() : null;
            if (lady != null)
            {
                _herself = true;
                if (Host != null) Host.VashDueled = true;
                Equipment eq = OwnArmor(lady);
                ClearHorse(eq);

                Give(eq, EquipmentIndex.Head, VashVeilId);

                entries.Add(new Entry
                {
                    Who = lady, Group = Group.VashChampion, Lore = VashLore, Level = VashLevel, LichWay = true, Outfit = eq,
                    Extra = VashExtras(),
                });
                _boxVash = Host?.AgentOf(VashLadyId);
                if (_boxVash != null) Try("Vashti's seat", () => _boxVash.AgentVisuals?.SetVisible(false));
                Announce("sotor_gmr_duel_vash_guest");
                SotorLog.Info($"Gravemoot duel: Vashti takes her champion's place{(forced ? " (the console)" : " (she lost the joust)")}.");
            }
            else if (vash != null) entries.Add(new Entry { Who = vash, Group = Group.VashChampion, Outfit = OwnArmor(vash) });
            if (wraith != null)
            {
                Equipment eq = OwnArmor(wraith);
                ClearHorse(eq);
                entries.Add(new Entry { Who = wraith, Group = Group.WraithChampion, Lore = WraithLore, Level = WraithLevel, Outfit = eq });
            }
            foreach (var w in Wizards.OrderBy(_ => MBRandom.RandomInt()))
            {
                if (entries.Count >= MaxTeams) break;
                CharacterObject who = Get(w.Id);
                if (who == null) { SotorLog.Warn($"Gravemoot duel: no {w.Id}."); continue; }
                Equipment eq = OwnArmor(who);
                ClearHorse(eq);
                entries.Add(new Entry { Who = who, Group = Group.Other, Lore = w.Lore, Level = WizardLevel, Outfit = eq });
            }

            if (_herself) Try("Vashti's corner", () => FarFromYou(entries));

            var teams = new List<Team>();
            for (int i = 0; i < entries.Count; i++)
            {
                Team team = AddTeam(i == 0 ? BattleSideEnum.Defender : BattleSideEnum.Attacker, i);
                _groupOf[team] = entries[i].Group;
                teams.Add(team);
            }
            Mission.PlayerTeam = teams[0];
            for (int i = 0; i < teams.Count; i++)
                for (int j = i + 1; j < teams.Count; j++)
                    teams[i].SetIsEnemyOf(teams[j], true);

            var casters = new List<(Agent Agent, Entry Entry)>();
            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                Team team = teams[i];
                float angle = MathF.PI / 2f + MathF.PI * 2f * i / entries.Count;
                Vec2 spot = SandCenter + new Vec2(MathF.Cos(angle) * RingX, MathF.Sin(angle) * RingY);
                Vec2 inward = (SandCenter - spot).Normalized();
                Vec2 side = new Vec2(-inward.y, inward.x);
                Formation formation = team.GetFormation(FormationClass.Infantry);
                formation.BeginSpawn(e.Count, false);
                for (int k = 0; k < e.Count; k++)
                {
                    Vec2 at = spot + side * ((k - (e.Count - 1) / 2f) * NebSpacing);
                    Agent agent = Spawn(e.Each != null && k < e.Each.Count ? e.Each[k] : e.Who, e.Group, team, formation, OnSand(at), inward, e.Outfit.Clone(false), false, true);
                    _teamOf[agent] = team;
                    if (e.Lore != null) casters.Add((agent, e));
                    if (e.LichWay)
                    {
                        _vashAgent = agent;
                        _vashSpawnHealth = agent.Health;
                    }
                }
                formation.EndSpawn();
            }

            foreach (Team team in teams)
                team.GetFormation(FormationClass.Infantry).SetMovementOrder(MovementOrder.MovementOrderCharge);
            _casters.Clear();
            _casters.AddRange(casters);
            _torchesIn = TorchDelay;

            RaiseBarriers();
            SotorDamageHelper.SetSpellDamageScale(SpellDamage);
            if (_vashAgent != null) SotorDamageHelper.SetSpellDamageScaleFor(_vashAgent, VashSpellDamage);
            SotorLog.Info($"Gravemoot duel: {teams.Count} teams (Mission.Teams {Mission.Teams.Count}), {casters.Count} wizards "
                          + $"[{string.Join(", ", casters.Select(c => c.Entry.Who.StringId + ":" + c.Entry.Lore + "/" + c.Entry.Level))}].");
        }

        private static CharacterObject Lady()
        {
            CharacterObject lady = null;
            Try("Vashti's hero", () => lady = CampaignBehaviors.SotorMentorHeroes.Vash()?.CharacterObject);
            return lady ?? Get(VashLadyId);
        }

        private float _vashSpawnHealth;

        private void VashAtFull()
        {
            if (_vashAgent == null || !_vashAgent.IsActive()) return;
            float lost = MathF.Max(0f, _vashSpawnHealth - _vashAgent.Health);
            _vashAgent.Health = MathF.Max(1f, _vashAgent.HealthLimit - lost);
            if (lost > 0f) SotorLog.Info($"Gravemoot duel: Vashti lost {lost:0} hit points before the horn; they stay lost.");
            Hero hero = _vashAgent.GetHero();

            if (hero != null && hero.GetExtendedInfo() != null)
                hero.AddWindsOfMagic(MathF.Min(hero.GetMaxWindsOfMagic(), VashWinds) - hero.GetWindsOfMagic());
            SotorLog.Info($"Gravemoot duel: Vashti at the horn: {_vashAgent.Health:0}/{_vashAgent.HealthLimit:0} hit points, "
                          + (hero != null && hero.GetExtendedInfo() != null
                              ? $"her hero's {hero.GetWindsOfMagic():0}/{hero.GetMaxWindsOfMagic():0} Winds."
                              : $"the duel's {VashWinds:0} Winds (no hero Winds)."));
        }

        private static Vec2 RingSpot(int i, int count)
        {
            float angle = MathF.PI / 2f + MathF.PI * 2f * i / count;
            return SandCenter + new Vec2(MathF.Cos(angle) * RingX, MathF.Sin(angle) * RingY);
        }

        private static void FarFromYou(List<Entry> entries)
        {
            int her = entries.FindIndex(e => e.LichWay);
            if (her <= 0) return;
            Vec2 you = RingSpot(0, entries.Count);
            int far = her;
            for (int i = 1; i < entries.Count; i++)
                if (RingSpot(i, entries.Count).DistanceSquared(you) > RingSpot(far, entries.Count).DistanceSquared(you)) far = i;
            if (far != her) (entries[her], entries[far]) = (entries[far], entries[her]);
            SotorLog.Info($"Gravemoot duel: Vashti starts in slot {far} of {entries.Count}, {RingSpot(far, entries.Count).Distance(you):0} m from you.");

            int wraith = entries.FindIndex(e => e.Group == Group.WraithChampion);
            if (wraith <= 0) return;
            Vec2 lady = RingSpot(far, entries.Count);
            int away = wraith;
            for (int i = 1; i < entries.Count; i++)
                if (i != far && RingSpot(i, entries.Count).DistanceSquared(lady) > RingSpot(away, entries.Count).DistanceSquared(lady)) away = i;
            if (away != wraith) (entries[wraith], entries[away]) = (entries[away], entries[wraith]);
            SotorLog.Info($"Gravemoot duel: the Hell Wraith starts in slot {away}, {RingSpot(away, entries.Count).Distance(lady):0} m from Vashti.");
        }

        protected override void OnGo()
        {
            int armed = 0;
            foreach (var (agent, e) in _casters)
            {
                if (agent == null || !agent.IsActive()
                    || !SotorApprenticeCaster.EquipSchool(agent, e.Lore, e.Level, e.Extra, e.LichWay ? VashWinds : 0f, DuelNoHexes, DuelHexesKept)) continue;
                armed++;
                if (!e.LichWay) continue;
                SotorDuelWizardAIComponent.FightLikeTheLich(agent, VashDecideEvery);

                SotorNecromanticChampionHelper.SetPiecesFor(agent, SotorRogueNecromancer.MarshalPieces);
            }
            if (_vashAgent != null && _vashAgent.IsActive())
            {
                Try("Vashti at full", VashAtFull);
                Announce("sotor_gmr_duel_vash_horn", VashLadyId);
            }
            SotorDuelWizardAIComponent.Pace(RestAfterCast, FirstCastMin, FirstCastMax);
            SotorLog.Info($"Gravemoot duel: the horn; {armed} of {_casters.Count} wizards casting (spells at {SpellDamage:P0}, "
                          + $"{RestAfterCast:0} s between a wizard's spells, the first in {FirstCastMin:0.#}-{FirstCastMax:0} s).");
            _casters.Clear();
        }

        protected override void ClearSand()
        {
            EndTheBarriers();
            LowerDome();
            PutOutTorches();
            if (_boxVash == null) return;
            Agent seat = _boxVash;
            _boxVash = null;
            if (Winner == Group.VashChampion) Try("Vashti's seat", () => seat.AgentVisuals?.SetVisible(true));
            else
            {

                Try("Vashti's chair", () => SotorGravemootPreview.ForgetSeat(seat, true));
                Try("Vashti's seat", () => SotorGravemootPreview.LeaveSeatAndFade(seat, false));
            }
        }

        private static void EndTheBarriers()
        {
            SotorDamageHelper.SetSpellDamageScale(1f);
            SotorDuelWizardAIComponent.StopPacing();
            SotorNecromanticChampionHelper.ClearPiecesFor();
        }

        private readonly List<(Agent Agent, Entry Entry)> _casters = new List<(Agent Agent, Entry Entry)>();

        private static Equipment FireBalls(CharacterObject neb)
        {
            Equipment eq = OwnArmor(neb);
            if (Item(FireBallsId) == null)
            {
                SotorLog.Warn($"Gravemoot duel: no {FireBallsId}; Nebby's three fight with their own weapons.");
                return eq;
            }
            EquipmentElement melee = EquipmentElement.Invalid;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                ItemObject item = eq[slot].Item;
                if (item?.PrimaryWeapon != null && item.PrimaryWeapon.IsMeleeWeapon && item.Type != ItemObject.ItemTypeEnum.Shield) { melee = eq[slot]; break; }
            }
            ClearWeapons(eq);
            Give(eq, EquipmentIndex.Weapon0, SlingId);
            Give(eq, EquipmentIndex.Weapon1, FireBallsId);
            Give(eq, EquipmentIndex.Weapon2, FireBallsId);
            if (!melee.IsEmpty) eq[EquipmentIndex.Weapon3] = melee;
            return eq;
        }

        internal void RaiseBarriers()
        {
            if (_dome != null) return;
            Try("the magical barriers", RaiseDome);
            if (_dome != null) SotorLog.Info($"Gravemoot duel: the magical barriers are up over the sand{(IsActive ? "" : ", the duel still to come")}.");
        }

        private void RaiseDome()
        {
            _dome = GameEntity.Instantiate(Mission.Scene, DomePrefab, false, false, string.Empty);
            if (_dome == null)
            {
                SotorLog.Warn($"Gravemoot duel: no {DomePrefab}; no barriers.");
                return;
            }
            MatrixFrame frame = MatrixFrame.Identity;
            frame.origin = OnSand(SandCenter);
            frame.rotation.ApplyScaleLocal(new Vec3(DomeHalfX / DomeRadius, DomeHalfY / DomeRadius, DomeHalfZ / DomeRadius));
            _dome.SetFrame(ref frame, true);
            _domeTime = 0f;
            DomeStrength(DomeMinAlpha);
        }

        private void BreatheDome(float dt)
        {
            _domeTime += dt;
            float s = 0.5f - 0.5f * MathF.Cos(MathF.PI * 2f * _domeTime / DomePulse);
            DomeStrength(DomeMinAlpha + (DomeMaxAlpha - DomeMinAlpha) * s);
        }

        private void DomeStrength(float k)
        {
            uint grey = (uint)MathF.Round(MathF.Clamp(k, 0f, 1f) * 255f);
            _dome.SetFactorColor(0xFF000000u | (grey << 16) | (grey << 8) | grey);
            _dome.SetAlpha(k);
        }

        private void LightTorches()
        {
            int lit = 0;
            string first = null;
            foreach (Agent agent in Contestants.Keys)
            {
                if (agent == null || agent == Agent.Main || !agent.IsActive() || _torches.ContainsKey(agent)) continue;
                SotorBeltTorch torch = SotorBeltTorch.On(Mission.Scene, agent, out string why);
                if (first == null) first = why;
                if (torch == null) continue;
                _torches[agent] = torch;
                lit++;
            }
            SotorLog.Info($"Gravemoot duel: a torch on {lit} belt(s); the first: {first ?? "none"}.");
        }

        private void PutOutTorches()
        {
            foreach (SotorBeltTorch torch in _torches.Values) torch.PutOut();
            _torches.Clear();
            _torchesIn = -1f;
        }

        private void LowerDome()
        {
            if (_dome == null) return;
            GameEntity dome = _dome;
            _dome = null;
            Try("the barriers' fall", () => dome.Remove(0));
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);

            if (_dome != null) Try("the barriers' breath", () => BreatheDome(dt));
            if (!IsActive) return;
            if (_torchesIn > 0f)
            {
                _torchesIn -= dt;
                if (_torchesIn <= 0f) Try("the belt torches", LightTorches);
            }
            if (_torches.Count > 0) Try("the torches' light", () => { foreach (SotorBeltTorch torch in _torches.Values) torch.Follow(); });
            if (_tookFireBalls.Count > 0) DropTakenFireBalls();
            if (_vashAgent != null && !Over && _vashAgent.IsActive())
            {
                _vashWindsIn -= dt;
                if (_vashWindsIn <= 0f)
                {
                    _vashWindsIn = 1f;
                    Try("Vashti's Winds", () =>
                    {
                        Hero hero = _vashAgent.GetHero();
                        if (hero == null || hero.GetExtendedInfo() == null) return;
                        float room = MathF.Min(hero.GetMaxWindsOfMagic(), VashWinds) - hero.GetWindsOfMagic();
                        if (room > 0f) hero.AddWindsOfMagic(MathF.Min(room, VashWindsPerSecond));
                    });
                }
            }

            while (_toCrumble.Count > 0)
            {
                Team team = _toCrumble.Dequeue();
                Try("the crumbling", () => Crumble(a => a.Team == team));
            }

            if (_crumbleAll)
            {
                if (!Over) _crumbleAll = false;
                Try("the crumbling", () => Crumble(_ => true));
            }
        }

        protected override void OnFallen(Agent fallen, Agent by, AgentState state)
        {
            if (fallen != null && _torches.TryGetValue(fallen, out SotorBeltTorch torch))
            {
                _torches.Remove(fallen);
                torch.PutOut();
            }
            if (fallen != null && fallen == _vashAgent)
            {
                Announce("sotor_gmr_duel_vash_down");
                if (Host != null) Host.YouOutlastedVash = Agent.Main != null && Agent.Main.IsActive();
                SotorLog.Info($"Gravemoot duel: Vashti is down ({by?.Character?.StringId ?? "nobody"}); you {(Agent.Main != null && Agent.Main.IsActive() ? "still stand" : "are down")}.");
            }
            if (!_teamOf.TryGetValue(fallen, out Team team)) return;
            if (!_out.Contains(team) && !Originals(team).Any(a => a != fallen))
            {
                _out.Add(team);
                _toCrumble.Enqueue(team);
                SotorLog.Info($"Gravemoot duel: {_groupOf[team]} ({fallen.Character?.StringId}) is out.");
            }
            var left = _groupOf.Keys.Where(t => !_out.Contains(t)).ToList();
            if (left.Count > 1) return;
            Decide(left.Count == 1 ? _groupOf[left[0]] : Group.Other, "the last wizard stands");
        }

        private IEnumerable<Agent> Originals(Team team) => _teamOf.Where(p => p.Value == team && p.Key.IsActive()).Select(p => p.Key);

        private void Decide(Group winner, string why)
        {
            string line = winner == Group.Player ? "sotor_gmr_duel_win_you" : winner == Group.NebThree ? "sotor_gmr_duel_win_neb"
                : winner == Group.VashChampion ? (_herself ? "sotor_gmr_duel_win_lady_vash" : "sotor_gmr_duel_win_vash") : "sotor_gmr_duel_win_other";
            Finish(line, $"{why}; {winner} won");
            _crumbleAll = true;
        }

        protected override void DecideOnSkip()
        {
            var left = _groupOf.Keys.Where(t => !_out.Contains(t) && Originals(t).Any()).ToList();
            bool wizardStands = left.Any(t => _groupOf[t] == Group.Other || _groupOf[t] == Group.WraithChampion);
            Team best = left.Where(t => _groupOf[t] == Group.NebThree || _groupOf[t] == Group.VashChampion)
                            .OrderByDescending(t => Originals(t).Count()).FirstOrDefault();
            Decide(!wizardStands && best != null ? _groupOf[best] : Group.Other, "skipped");
        }

        private void Crumble(System.Func<Agent, bool> which)
        {

            var raised = Mission.Agents.Where(a => a != null && a.IsActive() && a.IsHuman && !_teamOf.ContainsKey(a)
                                                   && a.Team != null && _groupOf.ContainsKey(a.Team) && which(a)).ToList();
            foreach (Agent a in raised)
            {
                var blow = new Blow(a.Index)
                {
                    DamageType = DamageTypes.Invalid,
                    BaseMagnitude = 10000f,
                    GlobalPosition = a.Position,
                    DamagedPercentage = 1f,
                };
                a.Die(blow, Agent.KillInfo.Invalid);
            }
            if (raised.Count > 0) SotorLog.Info($"Gravemoot duel: {raised.Count} raised dead crumbled.");
        }
    }
}
