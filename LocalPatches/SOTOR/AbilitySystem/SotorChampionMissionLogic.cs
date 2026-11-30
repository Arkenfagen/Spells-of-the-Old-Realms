using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public class SotorChampionMissionLogic : MissionLogic
    {
        private sealed class Bond
        {
            public Agent Caster;
            public Agent Champion;
            public Hero Hero;
            public int Pieces;
            public float DrainClock;
            public bool FallRequested;
            public bool Refunded;
            public int Kills;
            public float WindsGained;

            public float MaxHp;
            public float LastHealth;
            public float DamageTaken;
            public float Crumbled;
            public float RaisedAt;
            public bool Crumbling;

            public bool Reported;

            public bool Possessed;
        }

        private static readonly Dictionary<int, Bond> _byCaster = new Dictionary<int, Bond>();
        private static readonly Dictionary<int, float> _pendingUntil = new Dictionary<int, float>();
        private const float PendingWindow = 5f;

        private bool _resetThisMission;

        public static Agent ChampionOf(Agent caster)
        {
            if (caster == null || Mission.Current == null) return null;
            return _byCaster.TryGetValue(caster.Index, out Bond bond) && bond.Champion != null && bond.Champion.IsActive()
                ? bond.Champion : null;
        }

        public static bool HasChampion(Agent caster)
        {
            if (caster == null || Mission.Current == null) return false;
            if (_byCaster.TryGetValue(caster.Index, out Bond bond) && bond.Champion != null && bond.Champion.IsActive()) return true;
            return _pendingUntil.TryGetValue(caster.Index, out float until) && Mission.Current.CurrentTime < until;
        }

        public static void NoteCast(Agent caster)
        {
            if (caster == null || Mission.Current == null) return;
            _pendingUntil[caster.Index] = Mission.Current.CurrentTime + PendingWindow;
        }

        public static void OnChampionSpawned(Agent caster, Agent champion)
        {
            if (caster == null || champion == null) return;
            try
            {

                Hero hero = caster.GetHero();
                int pieces = SotorNecromanticChampionHelper.PiecesFor(caster);
                int perkHp = SotorNecromanticChampionHelper.PerkHitPoints(champion.Character);
                int hp = SotorNecromanticChampionHelper.MaxHealthFor(caster, pieces) + perkHp;
                champion.BaseHealthLimit = hp;
                champion.HealthLimit = hp;
                champion.Health = hp;

                AgentFlag flags = champion.GetAgentFlags();
                if (SotorNecromanticChampionHelper.HasPerk(champion.Character, DefaultPerks.TwoHanded.ProjectileDeflection))
                {
                    flags |= AgentFlag.CanDeflectArrowsWith2HSword;
                }

                if (SotorNecromanticChampionHelper.NeverBlocks(champion)) flags &= ~AgentFlag.CanDefend;
                champion.SetAgentFlags(flags);
                string enchanted = EnchantWeapon(champion) + EnchantArmor(champion);
                champion.UpdateAgentProperties();
                _byCaster[caster.Index] = new Bond
                {
                    Caster = caster, Champion = champion, Hero = hero, Pieces = pieces,
                    MaxHp = hp, LastHealth = hp, RaisedAt = Mission.Current?.CurrentTime ?? 0f,
                };
                _pendingUntil.Remove(caster.Index);
                var wielded = champion.WieldedWeapon;
                string weapon = wielded.IsEmpty || wielded.Item == null ? "nothing" : wielded.Item.Name.ToString();
                int weaponSwing = wielded.IsEmpty || wielded.CurrentUsageItem == null ? 0 : wielded.CurrentUsageItem.SwingSpeed;
                float swingMult = champion.GetAgentDrivenPropertyValue(DrivenProperty.SwingSpeedMultiplier);
                SotorLog.Info($"Champion: {caster.Name} raised {champion.Name} (caster level {pieces}, skills "
                              + $"{SotorNecromanticChampionHelper.SkillFor(pieces)}): {hp} HP ({perkHp} from perks), "
                              + $"{weapon} (swing speed {weaponSwing}, his swing x{swingMult:0.00}){enchanted}, "
                              + $"size {champion.AgentScale:0.000}, "
                              + $"crumbles {SotorNecromanticChampionHelper.DrainPerSecondFor(pieces)} HP/s, "
                              + $"{SotorNecromanticChampionHelper.WindsPerKill(caster, pieces):0.0} Winds per kill.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: setup after spawn failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const float EnchantmentDuration = 100000f;

        private static string EnchantWeapon(Agent champion)
        {
            string[] ids = SotorNecromanticChampionHelper.WeaponEnchantmentsFor(champion.Character);
            if (ids.Length == 0) return "";
            var component = champion.GetComponent<Items.SotorItemTraitAgentComponent>();
            if (component == null) return " (no enchantment component)";
            ItemObject weapon = null;
            for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots && weapon == null; slot++)
            {
                var item = champion.Equipment[slot];
                if (!item.IsEmpty && item.Item != null && item.CurrentUsageItem != null
                    && item.CurrentUsageItem.IsMeleeWeapon && !item.CurrentUsageItem.IsShield)
                {
                    weapon = item.Item;
                }
            }
            if (weapon == null) return " (no weapon to enchant)";
            var names = new List<string>();
            foreach (string id in ids)
            {
                var trait = Items.SotorItemTraitManager.GetTrait(id);
                if (trait == null)
                {
                    SotorLog.Warn($"Champion: enchantment '{id}' not found.");
                    continue;
                }
                component.AddTraitToWeapon(weapon, trait, EnchantmentDuration);
                names.Add(id);
            }
            return names.Count == 0 ? "" : " enchanted with " + string.Join(" + ", names);
        }

        private static string EnchantArmor(Agent champion)
        {
            var component = champion.GetComponent<Items.SotorItemTraitAgentComponent>();
            var equipment = champion.SpawnEquipment;
            if (component == null || equipment == null) return "";
            var names = new List<string>();
            foreach (var slot in SotorNecromanticChampionHelper.ArmorEnchantmentSlots)
            {
                string id = SotorNecromanticChampionHelper.ArmorEnchantmentFor(champion.Character, slot);
                if (id == null) continue;
                var item = equipment[slot].Item;
                var trait = Items.SotorItemTraitManager.GetTrait(id);
                if (item == null || trait == null)
                {
                    SotorLog.Warn($"Champion: armor enchantment '{id}' skipped ({(item == null ? $"no {slot} piece" : "not found")}).");
                    continue;
                }
                component.AddTraitToWeapon(item, trait, EnchantmentDuration);
                names.Add($"{SlotName(slot)} {id}");
            }
            return names.Count == 0 ? "" : ", armor: " + string.Join(", ", names);
        }

        private static string SlotName(EquipmentIndex slot)
        {
            switch (slot)
            {
                case EquipmentIndex.Head: return "Head";
                case EquipmentIndex.Body: return "Body";
                case EquipmentIndex.Leg: return "Legs";
                case EquipmentIndex.Gloves: return "Gloves";
                case EquipmentIndex.Cape: return "Cape";
                default: return slot.ToString();
            }
        }

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            Clear();
            _resetThisMission = true;
            Mission.OnBeforeAgentRemoved += BeforeAgentRemoved;
        }

        public override void OnMissionModeChange(MissionMode oldMissionMode, bool atStart)
        {
            base.OnMissionModeChange(oldMissionMode, atStart);
            try
            {
                var mode = Mission?.Mode ?? MissionMode.Battle;
                if (mode == MissionMode.Battle || mode == MissionMode.Stealth) return;
                ReturnAll("the mission left battle (" + mode + ")");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: mode change hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionResultReady(MissionResult missionResult)
        {
            base.OnMissionResultReady(missionResult);
            ReturnAll("the battle is over");

            ReportStanding("at the battle's end");
        }

        protected override void OnEndMission()
        {
            ReturnAll("the mission ends");
            if (Mission != null) Mission.OnBeforeAgentRemoved -= BeforeAgentRemoved;
            base.OnEndMission();
            ReportStanding("at the end");
            Clear();
        }

        private static void ReportStanding(string when)
        {
            foreach (Bond bond in _byCaster.Values)
            {
                if (bond.Reported || bond.Champion == null || !bond.Champion.IsActive()) continue;
                bond.Reported = true;
                Account(bond);
                SotorLog.Info($"Champion: {bond.Champion.Name} still standing {when} with {bond.Champion.Health:0} of "
                              + $"{bond.MaxHp:0} HP after {Seconds(bond):0} s and {bond.Kills} kill(s): took "
                              + $"{bond.DamageTaken:0} from enemies, {bond.Crumbled:0} crumbled away.");
            }
        }

        private static void Account(Bond bond)
        {
            float now = bond.Champion != null && bond.Champion.IsActive() ? bond.Champion.Health : 0f;
            if (bond.LastHealth > now) bond.DamageTaken += bond.LastHealth - now;
            bond.LastHealth = now;
        }

        private static float Seconds(Bond bond) => (Mission.Current?.CurrentTime ?? bond.RaisedAt) - bond.RaisedAt;

        private static void Clear()
        {
            _byCaster.Clear();
            _pendingUntil.Clear();
        }

        public override void OnMissionTick(float dt)
        {
            if (!_resetThisMission)
            {
                _resetThisMission = true;
                Clear();
            }
            if (_byCaster.Count == 0) return;

            foreach (Bond bond in _byCaster.Values.ToList())
            {
                try
                {
                    if (bond.Champion == null || !bond.Champion.IsActive())
                    {
                        Fall(bond, "gone");
                        continue;
                    }
                    if (bond.FallRequested || bond.Caster == null || !bond.Caster.IsActive())
                    {
                        Destroy(bond);
                        continue;
                    }

                    if (bond.Possessed && Agent.Main != bond.Champion)
                    {
                        bond.Possessed = false;
                        if (bond.Caster.IsActive() && bond.Caster != Agent.Main && bond.Caster.Controller == AgentControllerType.None)
                        {
                            bond.Caster.Controller = AgentControllerType.AI;
                        }
                        SotorLog.Info($"Champion: the player left {bond.Champion.Name} by other means; the body of "
                                      + $"{bond.Hero?.Name} is {(bond.Caster == Agent.Main ? "the player again" : "now under the AI")}.");
                    }
                    SyncDefend(bond.Champion);

                    if (bond.Possessed)
                    {

                        bond.Caster.GetComponent<StatusEffects.StatusEffectComponent>()?.RunStatusEffect(
                            SotorNecromanticChampionHelper.BodyWardStatusId, bond.Caster, WardRefresh, false);
                    }

                    Account(bond);
                    bond.DrainClock += dt;
                    while (bond.DrainClock >= 1f)
                    {
                        bond.DrainClock -= 1f;
                        float before = bond.Champion.Health;
                        bond.Champion.Health = Math.Max(1f, before - SotorNecromanticChampionHelper.DrainPerSecondFor(bond.Pieces));
                        bond.Crumbled += before - bond.Champion.Health;
                    }
                    bond.LastHealth = bond.Champion.Health;
                    if (bond.Champion.Health <= 1f)
                    {
                        Destroy(bond);
                    }
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Champion: tick failed ({ex.GetType().Name}): {ex.Message}");
                    _byCaster.Remove(bond.Caster?.Index ?? -1);
                }
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            if (_byCaster.Count == 0 || affectedAgent == null) return;
            try
            {
                foreach (Bond bond in _byCaster.Values.ToList())
                {
                    if (bond.Champion == affectedAgent)
                    {
                        if (!bond.Crumbling) Account(bond);
                        Fall(bond, bond.Crumbling ? "crumbled" : agentState.ToString());
                        return;
                    }

                    if (bond.Caster == affectedAgent)
                    {
                        bond.FallRequested = true;
                        return;
                    }
                }

                if (affectorAgent == null || !affectedAgent.IsHuman) return;
                if (agentState != AgentState.Killed && agentState != AgentState.Unconscious) return;
                foreach (Bond bond in _byCaster.Values)
                {
                    if (bond.Champion != affectorAgent || !affectedAgent.IsEnemyOf(bond.Champion)) continue;
                    float winds = SotorNecromanticChampionHelper.WindsPerKill(bond.Caster, bond.Pieces);
                    if (bond.Hero != null)
                    {
                        bond.Hero.AddWindsOfMagic(winds, allowOverMax: true);
                        int xp = SotorNecromanticChampionHelper.XpPerVictimLevel * Math.Max(1, affectedAgent.Character?.Level ?? 1);
                        SotorSpellcraftHelper.GrantAbilityOutcomeXp(bond.Hero, xp, singleTarget: false);
                    }
                    else if (Missions.SotorApprenticeWinds.IsTracked(bond.Caster))
                    {

                        Missions.SotorApprenticeWinds.Add(bond.Caster, winds);
                    }
                    else return;
                    bond.Kills++;
                    bond.WindsGained += winds;
                    if (agentState == AgentState.Killed) BaptisedInBlood(bond);
                    SotorLog.Debug($"Champion: {bond.Champion.Name} took {affectedAgent.Name}; +{winds:0.0} Winds to {bond.Caster.Name}.");
                    return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: removal hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void BaptisedInBlood(Bond bond)
        {
            var perk = DefaultPerks.TwoHanded.BaptisedInBlood;
            if (!SotorNecromanticChampionHelper.HasPerk(bond.Champion.Character, perk)) return;
            var weapon = bond.Champion.WieldedWeapon;
            var weaponClass = weapon.IsEmpty || weapon.CurrentUsageItem == null ? WeaponClass.Undefined : weapon.CurrentUsageItem.WeaponClass;
            if (weaponClass != WeaponClass.TwoHandedSword && weaponClass != WeaponClass.TwoHandedPolearm
                && weaponClass != WeaponClass.TwoHandedAxe && weaponClass != WeaponClass.TwoHandedMace) return;
            var roster = bond.Hero?.PartyBelongedTo?.MemberRoster;
            if (roster == null || roster.TotalRegulars <= 0) return;
            for (int i = 0; i < roster.Count; i++)
            {
                var element = roster.GetElementCopyAtIndex(i);
                if (!element.Character.IsHero && element.Character.IsInfantry)
                {
                    roster.AddXpToTroopAtIndex(i, (int)perk.PrimaryBonus * element.Number);
                }
            }
        }

        private const float WardRefresh = 1f;

        public static bool PossessionAllowedHere()
        {
            var mission = Mission.Current;
            return mission != null && mission.GetMissionBehavior<BattleEndLogic>() != null
                   && !AbilityMissionModeHelper.IsArenaOrTournamentMission(mission)
                   && !AbilityMissionModeHelper.IsFourberieMission(mission);
        }

        public static string PossessBlockReason(Agent caster)
        {
            var mission = Mission.Current;
            if (caster == null || !caster.IsMainAgent || !caster.IsActive()) return "the caster is not the player's active agent";
            if (mission == null) return "no mission";
            if (mission.GetMissionBehavior<BattleEndLogic>() == null) return "not a battle (no BattleEndLogic)";
            if (AbilityMissionModeHelper.IsArenaOrTournamentMission(mission)) return "an arena or tournament";
            if (AbilityMissionModeHelper.IsFourberieMission(mission)) return "a Fourberie mission";
            if (!_byCaster.TryGetValue(caster.Index, out Bond bond)) return "no champion bond (he has not landed yet?)";
            if (bond.Hero == null) return "a troop's champion (the Rogue Necromancer's) is never possessed";
            if (bond.Possessed) return "already possessed";
            if (bond.Champion == null || !bond.Champion.IsActive()) return "the champion is gone";
            return "";
        }

        public static bool CanPossess(Agent caster)
        {
            if (caster == null || !caster.IsMainAgent || !caster.IsActive() || !PossessionAllowedHere()) return false;
            return _byCaster.TryGetValue(caster.Index, out Bond bond) && !bond.Possessed && bond.Hero != null
                   && bond.Champion != null && bond.Champion.IsActive();
        }

        public static bool IsPossessedChampion(Agent agent)
        {
            return agent != null && _byCaster.Values.Any(b => b.Possessed && b.Champion == agent);
        }

        public static void Possess(Agent caster)
        {
            if (!CanPossess(caster)) return;
            Bond bond = _byCaster[caster.Index];
            try
            {
                Agent champion = bond.Champion;
                caster.Controller = AgentControllerType.None;
                champion.Controller = AgentControllerType.Player;
                SyncDefend(champion);
                bond.Possessed = true;
                caster.GetComponent<StatusEffects.StatusEffectComponent>()?.RunStatusEffect(
                    SotorNecromanticChampionHelper.BodyWardStatusId, caster, WardRefresh, false);
                InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_champion_possessed")));
                SotorLog.Info($"Champion: {bond.Hero?.Name} possesses {champion.Name}; the body is warded "
                              + $"({SotorNecromanticChampionHelper.BodyWardFor(bond.Pieces) * 100f:0}% physical).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: possession failed ({ex.GetType().Name}): {ex.Message}");
                ReturnToBody(bond, "possession failed");
            }
        }

        private static void SyncDefend(Agent champion)
        {
            if (champion == null || !champion.IsActive()) return;
            AgentFlag flags = champion.GetAgentFlags();
            bool wants = champion.Controller == AgentControllerType.Player
                         || !SotorNecromanticChampionHelper.NeverBlocks(champion);
            bool has = (flags & AgentFlag.CanDefend) != 0;
            if (wants == has) return;
            champion.SetAgentFlags(wants ? flags | AgentFlag.CanDefend : flags & ~AgentFlag.CanDefend);
            champion.UpdateAgentProperties();
        }

        public static void ReturnFromChampion(Agent champion)
        {
            Bond bond = _byCaster.Values.FirstOrDefault(b => b.Possessed && b.Champion == champion);
            if (bond != null) ReturnToBody(bond, "the spell key");
        }

        private static void ReturnAll(string why)
        {
            foreach (Bond bond in _byCaster.Values.ToList())
            {
                if (bond.Possessed) ReturnToBody(bond, why);
            }
        }

        private static void ReturnToBody(Bond bond, string why, bool bodyFalling = false)
        {
            if (bond == null || !bond.Possessed) return;
            bond.Possessed = false;
            try
            {
                Agent caster = bond.Caster;
                Agent champion = bond.Champion;
                if (caster == null || (!bodyFalling && !caster.IsActive()))
                {

                    SotorLog.Info($"Champion: the body of {bond.Hero?.Name} fell while he was in {champion?.Name}.");
                    return;
                }
                caster.ClearTargetFrame();
                caster.Controller = AgentControllerType.Player;
                if (champion != null && champion.IsActive())
                {
                    champion.Controller = AgentControllerType.AI;
                    SyncDefend(champion);
                }
                SotorLog.Info($"Champion: {bond.Hero?.Name} returns to his body ({why}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: return to the body failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void BeforeAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow killingBlow)
        {
            try
            {
                if (affectedAgent == null) return;
                Bond bond = _byCaster.Values.FirstOrDefault(b => b.Possessed && b.Champion == affectedAgent);
                if (bond != null)
                {
                    ReturnToBody(bond, "the champion fell");
                    return;
                }

                bond = _byCaster.Values.FirstOrDefault(b => b.Possessed && b.Caster == affectedAgent);
                if (bond != null) ReturnToBody(bond, "the body fell", bodyFalling: true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: before-removal hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void OnHideoutDuelStarting()
        {
            ReturnAll("the hideout duel");
            foreach (Bond bond in _byCaster.Values.ToList())
            {
                try
                {
                    bond.Refunded = true;
                    Destroy(bond);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Champion: could not dismiss him for the duel ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private static void Destroy(Bond bond)
        {
            bond.FallRequested = false;
            bond.Crumbling = true;
            Agent champion = bond.Champion;
            if (champion == null || !champion.IsActive())
            {
                Fall(bond, "gone");
                return;
            }
            var crumble = new Blow(champion.Index)
            {
                DamageType = DamageTypes.Invalid,
                BaseMagnitude = 10000f,
                GlobalPosition = champion.Position,
                DamagedPercentage = 1f,
            };
            champion.Die(crumble, Agent.KillInfo.Invalid);
            if (_byCaster.ContainsKey(bond.Caster.Index))
            {
                Fall(bond, "crumbled");
            }
        }

        private static void Fall(Bond bond, string how)
        {
            if (bond?.Caster == null) return;
            _byCaster.Remove(bond.Caster.Index);

            int cooldown = bond.Refunded ? 0 : SotorNecromanticChampionHelper.CooldownFor(bond.Pieces);
            try
            {
                var component = bond.Caster.GetComponent<AbilityComponent>();
                if (component != null)
                {
                    foreach (var ability in component.KnownAbilitySystem)
                    {
                        if (ability != null && ability.StringID == SotorNecromanticChampionHelper.AbilityId)
                        {
                            ability.SetCoolDown(cooldown);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion: could not start the cooldown ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Champion: {bond.Champion?.Name} fell ({how}) after {Seconds(bond):0} s and {bond.Kills} kill(s), "
                          + $"{bond.WindsGained:0.0} Winds to {bond.Caster.Name}; of {bond.MaxHp:0} HP he took "
                          + $"{bond.DamageTaken:0} from enemies and {bond.Crumbled:0} crumbled away; cooldown {cooldown}s.");
        }
    }
}
