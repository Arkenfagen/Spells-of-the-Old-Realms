using System;
using System.Collections.Generic;
using SandBox.Missions.MissionLogics.Hideout;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorServantClaimFight : MissionLogic
    {
        private static SotorServantClaimFight _current;

        private bool _checked, _on, _assault;
        private Agent _boss;
        private bool _armDue, _armed;
        private float _startedAt = -1f;
        private bool _door, _bark;
        private int _fallen;

        private const float DoorAfter = 3f;
        private const int BarkAfterFallen = 6;
        private const int RibbonMs = 4500;

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            _current = this;
        }

        public override void OnRemoveBehavior()
        {
            if (_current == this) _current = null;
            base.OnRemoveBehavior();
        }

        private bool On()
        {
            if (_checked) return _on;
            _checked = true;
            try
            {
                if (Campaign.Current == null) return false;
                _assault = Mission.GetMissionBehavior<HideoutMissionController>() != null;
                bool ambush = Mission.GetMissionBehavior<HideoutAmbushMissionController>() != null;
                if (!_assault && !ambush) return false;
                Settlement s = SotorRestlessCryptBehavior.FightSettlement();
                _on = s != null && SotorServant.IsHisBarrow(s);
                if (_on) SotorLog.Info($"Servant: the fight for his barrow {s.StringId} ({(_assault ? "the assault" : "sneaking in")}).");
            }
            catch (Exception ex)
            {
                _on = false;
                SotorLog.Warn($"Servant: the claim fight check failed ({ex.GetType().Name}): {ex.Message}");
            }
            return _on;
        }

        internal static bool HoldsCasting(Agent a)
        {
            var c = _current;
            if (c == null || a == null || c._boss == null || a != c._boss) return false;
            Mission m = Mission.Current;
            if (m == null || !ReferenceEquals(c.Mission, m)) return false;
            if (m.Mode == MissionMode.CutScene) return true;
            return a.Team == null || m.PlayerTeam == null || !a.Team.IsEnemyOf(m.PlayerTeam);
        }

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            try
            {
                if (agent == null || !On() || !SotorServant.IsServant(agent.Character)) return;
                _boss = agent;
                _armDue = true;
                SotorServant.MarkMet();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: his agent check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionTick(float dt)
        {
            if (!On()) return;
            try
            {
                if (_armDue && !_armed && _boss != null && _boss.IsActive())
                {
                    _armDue = false;
                    Arm();
                }
                Agent main = Agent.Main;
                if (main == null || !main.IsActive()) return;
                if (_startedAt < 0f) _startedAt = Mission.CurrentTime;
                float since = Mission.CurrentTime - _startedAt;
                if (!_door && _assault && since >= DoorAfter)
                {
                    _door = true;
                    Ribbon("sotor_servant_claim_door", true);
                }
            }
            catch (Exception ex)
            {
                _on = false;
                SotorLog.Warn($"Servant: the claim fight's tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            try
            {
                if (!_on || affectedAgent == null || !affectedAgent.IsHuman || affectedAgent == _boss) return;
                Team player = Mission.PlayerTeam;
                if (player == null || affectedAgent.Team == null || !affectedAgent.Team.IsEnemyOf(player)) return;
                _fallen++;

                if (!_bark && _assault && _fallen >= BarkAfterFallen && _boss != null && _boss.IsActive())
                {
                    _bark = true;
                    Ribbon("sotor_servant_claim_bark_1", true);
                }
            }
            catch
            {

            }
        }

        private void Arm()
        {
            try
            {
                Hero hero = _boss.GetHero();
                float pool = hero != null && hero.GetExtendedInfo() != null ? hero.GetMaxWindsOfMagic() : 0f;
                var extra = new List<string> { SotorNecromanticChampionHelper.AbilityId };
                bool casts = SotorApprenticeCaster.EquipSchool(_boss, SotorLores.LoreOfNecromancy, SpellCastingLevel.Master, extra, pool);
                _armed = true;
                if (!casts) return;
                SotorNecromanticChampionHelper.SetPiecesFor(_boss, SotorRogueNecromancer.ChampionPieces);
                if (hero != null && hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
                SotorLog.Info($"Servant: the Master Necromancer casts Necromancy at Master, his champion at step {SotorRogueNecromancer.ChampionPieces}; {pool:0} Winds.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: his magic failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Ribbon(string id, bool his)
        {
            try
            {
                BasicCharacterObject who = his ? (_boss?.Character ?? SotorServant.Find()?.CharacterObject) : null;
                TaleWorlds.Localization.TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, RibbonMs, who, null, "");

                CharacterObject voice = his
                    ? (who as CharacterObject ?? SotorServant.Find()?.CharacterObject)
                    : (SotorCaliban.Find()?.CharacterObject
                       ?? TaleWorlds.ObjectSystem.MBObjectManager.Instance?.GetObject<CharacterObject>(SotorMentorHeroes.CalibanId));
                if (voice != null) SotorVoiceActingCompat.Speak(null, voice, line.ToString());
                else SotorLog.Warn($"Servant: no voice for the line {id} ({(his ? "the Master Necromancer" : "Caliban")} not found).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: the line {id} could not be shown ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
