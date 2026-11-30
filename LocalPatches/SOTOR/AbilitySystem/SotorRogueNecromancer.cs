using System.Collections.Generic;
using SOTOR.AbilitySystem.Missions;
using SOTOR.AbilitySystem.Rivals;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorRogueNecromancer
    {
        public const string TroopId = "sotor_rogue_necromancer";

        private const int CasterBand = 4;

        public const int ChampionPieces = 2;

        private static readonly List<string> CasterAttributes = new List<string> { "AbilityUser", "SpellCaster" };

        private static List<string> _spells;

        public const string AncientLichId = "sotor_ancient_lich";

        public const int MarshalPieces = 3;
        public const int LichChampionPieces = SotorArcaneConduitHelper.MythicPieces;
        private static readonly string[] AncientLichDarkMagic = { "DeathSpasm", "ScreamingSkull", "SoulRain" };

        public static bool Is(BasicCharacterObject character) => character != null && (character.StringId == TroopId || character.StringId == AncientLichId);

        public static bool IsAncientLich(BasicCharacterObject character) => character != null && character.StringId == AncientLichId;

        public const string VisitingLichId = "sotor_visiting_lich";

        public const string VeiledLichId = "sotor_veiled_lich";

        public static bool IsVeiledLich(BasicCharacterObject character) => character != null && character.StringId == VeiledLichId;

        public static bool IsLich(BasicCharacterObject character) => character != null
            && (character.StringId == AncientLichId || character.StringId == VisitingLichId || character.StringId == VeiledLichId);

        public static bool IsCaster(BasicCharacterObject character) => Is(character) || CastsAsLich(character);

        public static bool CastsAsLich(BasicCharacterObject character) => IsLich(character)
            || (character != null && SotorMythicHooks.Ask(() => SotorMythicHooks.CastsAsLich(character), false));

        public static bool IsVisitingLich(BasicCharacterObject character) => character != null && character.StringId == VisitingLichId;

        public static CharacterObject Troop => TaleWorlds.ObjectSystem.MBObjectManager.Instance?.GetObject<CharacterObject>(TroopId);

        public static List<string> AbilitiesFor(Agent agent)
        {
            if (!IsCaster(agent?.Character)) return null;
            if (_spells == null)
            {
                var list = new List<string>();
                foreach (var template in AbilityFactory.GetTemplatesByLore(SotorLores.LoreOfNecromancy))
                {
                    if (template?.StringID != null) list.Add(template.StringID);
                }
                _spells = list;
                SotorLog.Info($"RogueNecromancer: casts {list.Count} spell(s): [{string.Join(", ", list)}].");
            }

            if (IsVisitingLich(agent.Character)) return VisitingLichAbilities();
            if (IsVeiledLich(agent.Character)) return VeiledLichAbilities();

            if (!IsLich(agent.Character) && !Is(agent.Character))
            {
                var own = SotorMythicHooks.Ask(() => SotorMythicHooks.LichLikeAbilities(agent.Character), null);
                if (own != null) return own;
            }
            var abilities = new List<string>(_spells) { SotorNecromanticChampionHelper.AbilityId };

            if (IsLich(agent.Character) && AbilityFactory.GetTemplate(SotorMythicPowers.BlastOfAgonyId) != null)
                abilities.Add(SotorMythicPowers.BlastOfAgonyId);

            if (IsAncientLich(agent.Character))
            {
                foreach (string id in AncientLichDarkMagic)
                    if (AbilityFactory.GetTemplate(id) != null && !abilities.Contains(id)) abilities.Add(id);
                foreach (string lore in new[] { SotorLores.DarkMagic, SotorLores.LoreOfDeath })
                    foreach (var template in AbilityFactory.GetTemplatesByLore(lore))
                        if (template?.StringID != null && !abilities.Contains(template.StringID))
                            abilities.Add(template.StringID);
            }

            if (IsAncientLich(agent.Character) && AbilityFactory.GetTemplate(SotorArcaneConduitHelper.AbilityId) != null
                && !abilities.Contains(SotorArcaneConduitHelper.AbilityId))
                abilities.Add(SotorArcaneConduitHelper.AbilityId);
            return abilities;
        }

        private static List<string> VisitingLichAbilities()
        {
            var abilities = new List<string>(_spells) { SotorNecromanticChampionHelper.AbilityId };
            foreach (string lore in new[] { SotorLores.DarkMagic, SotorLores.LoreOfLight })
            {
                foreach (var template in AbilityFactory.GetTemplatesByLore(lore))
                {
                    if (template?.StringID != null && !abilities.Contains(template.StringID)) abilities.Add(template.StringID);
                }
            }
            if (AbilityFactory.GetTemplate(SotorMythicPowers.BlastOfAgonyId) != null) abilities.Add(SotorMythicPowers.BlastOfAgonyId);
            if (AbilityFactory.GetTemplate(SotorArcaneConduitHelper.AbilityId) != null) abilities.Add(SotorArcaneConduitHelper.AbilityId);
            if (!_visitingLogged)
            {
                _visitingLogged = true;
                SotorLog.Info($"RogueNecromancer: the Visiting Lich casts {abilities.Count}: [{string.Join(", ", abilities)}].");
            }
            return abilities;
        }

        private static bool _visitingLogged;

        private static List<string> VeiledLichAbilities()
        {
            var abilities = new List<string>(_spells) { SotorNecromanticChampionHelper.AbilityId };
            foreach (string lore in new[] { SotorLores.DarkMagic, SotorLores.LoreOfHeavens })
                foreach (var template in AbilityFactory.GetTemplatesByLore(lore))
                    if (template?.StringID != null && !abilities.Contains(template.StringID)) abilities.Add(template.StringID);
            if (AbilityFactory.GetTemplate(SotorMythicPowers.BlastOfAgonyId) != null) abilities.Add(SotorMythicPowers.BlastOfAgonyId);
            if (!_veiledLogged)
            {
                _veiledLogged = true;
                SotorLog.Info($"RogueNecromancer: the Veiled Lich casts {abilities.Count}: [{string.Join(", ", abilities)}].");
            }
            return abilities;
        }

        private static bool _veiledLogged;

        public static List<string> AttributesFor(Agent agent)
        {
            return IsCaster(agent?.Character) ? new List<string>(CasterAttributes) : null;
        }

        public static int Spellcraft => SotorTraditions.SpellcraftForLevel(CasterBand, 0.5f);

        public static float MaxWinds => SotorSpellcraftHelper.BaseMaxWinds + SotorSpellcraftHelper.MaxWindsPerSpellcraftPoint * Spellcraft;
    }

    public static class SotorRogueNecromancerSurvival
    {
        private static bool _tried;

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                var type = HarmonyLib.AccessTools.TypeByName("SandBox.GameComponents.SandboxAgentDecideKilledOrUnconsciousModel");
                var method = type == null ? null : HarmonyLib.AccessTools.Method(type, "GetAgentStateProbability");
                if (method == null)
                {
                    SotorLog.Warn("RogueNecromancer: SandboxAgentDecideKilledOrUnconsciousModel.GetAgentStateProbability not found - he can still be killed.");
                    return;
                }
                harmony.Patch(method, postfix: new HarmonyLib.HarmonyMethod(typeof(SotorRogueNecromancerSurvival).GetMethod(
                    nameof(Postfix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                SotorLog.Info("RogueNecromancer: the Ancient Lich's troop is knocked out, never killed; the Necromancer rolls native's chance.");
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"RogueNecromancer: survival hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Postfix(Agent effectedAgent, ref float __result)
        {
            if (effectedAgent == null) return;
            var c = effectedAgent.Character;
            if (SotorRogueNecromancer.IsAncientLich(c) || SotorRogueNecromancer.IsVisitingLich(c) || SotorMythicHooks.AlwaysKnockedOut(c)) __result = 0f;
        }
    }

    public class SotorRogueNecromancerMissionLogic : MissionLogic
    {

        private Agent _fallenInDuel;

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            try
            {
                if (affectedAgent == null) return;

                if (!SotorRogueNecromancer.Is(affectedAgent.Character)
                    && !SotorMythicHooks.Ask(() => SotorMythicHooks.IsBarrowBoss(affectedAgent), false)) return;
                if (InHideoutDuel(Mission)) _fallenInDuel = affectedAgent;
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"RogueNecromancer: the duel's end check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionTick(float dt)
        {
            if (_fallenInDuel == null) return;
            Agent master = _fallenInDuel;
            _fallenInDuel = null;
            try
            {
                var raised = new List<Agent>();
                foreach (Agent a in Mission.Agents)
                {
                    if (a != null && a.IsActive() && !SotorNecromanticChampionHelper.IsChampion(a) && TriggeredScripts.SummonHelper.IsSummonOf(a, master))
                        raised.Add(a);
                }
                foreach (Agent a in raised)
                {
                    var crumble = new Blow(a.Index)
                    {
                        DamageType = DamageTypes.Invalid,
                        BaseMagnitude = 10000f,
                        GlobalPosition = a.Position,
                        DamagedPercentage = 1f,
                    };
                    a.Die(crumble, Agent.KillInfo.Invalid);
                }
                if (raised.Count > 0) SotorLog.Info($"BossDuel: {master.Name} fell in the duel; {raised.Count} of his raised dead crumbled with him.");
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"RogueNecromancer: his raised dead could not crumble ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool InHideoutDuel(Mission mission)
        {
            if (mission == null) return false;
            object c = mission.GetMissionBehavior<SandBox.Missions.MissionLogics.Hideout.HideoutMissionController>();
            string field = "_hideoutMissionState";
            if (c == null)
            {
                c = mission.GetMissionBehavior<SandBox.Missions.MissionLogics.Hideout.HideoutAmbushMissionController>();
                field = "_currentHideoutMissionState";
            }
            if (c == null) return false;
            object state = HarmonyLib.AccessTools.Field(c.GetType(), field)?.GetValue(c);
            return state != null && state.ToString() == "BossFightWithDuel";
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            try
            {
                if (agent == null || !agent.IsHuman || !SotorRogueNecromancer.IsCaster(agent.Character)) return;

                float max = SotorRogueNecromancer.MaxWinds;
                Hero lich = SotorRogueNecromancer.CastsAsLich(agent.Character) ? agent.GetHero() : null;
                if (lich != null)
                {
                    max = SotorSpellcraftHelper.GetMaxWinds(lich);
                    if (lich.GetExtendedInfo() != null)
                    {
                        lich.SetWindsOfMagic(lich.GetMaxWindsOfMagic());
                        SotorLog.Debug($"RogueNecromancer: '{agent.Name}' starts with his full {lich.GetWindsOfMagic():0} Winds.");
                    }
                }
                SotorApprenticeWinds.Initialize(agent, max);
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"RogueNecromancer: Winds setup failed for '{agent?.Name}': {ex.Message}");
            }
        }
    }
}
