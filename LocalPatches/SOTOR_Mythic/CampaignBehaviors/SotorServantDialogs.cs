using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServantDialogs
    {
        private const string G = "sotor_srv";
        private const int P = 660;
        private const string Close = "close_window";

        private const string LichWait = "sotor_mentor_lich_wait_choice", LichRisen = "sotor_mentor_lich_risen_choice", LichOk = "sotor_mentor_lich_ok";

        private const string LichSq = "sotor_mentor_lich_sq";

        private const string LineVar = "{SOTOR_SRV_LINE}";

        private const int MortMeeting = 307;

        private const string Hub = G + "_hub", Can = G + "_can", Task4 = G + "_task4", Task5 = G + "_task5", Riddle = G + "_riddle",
            How = G + "_how", Altar = G + "_altar", Doors = G + "_doors", Vessel = G + "_vessel", Self = G + "_self",
            Why = G + "_why", Cage = G + "_cage", MoW = G + "_mo_w", MoR = G + "_mo_r",
            MoWC = G + "_mo_wc", MoRC = G + "_mo_rc", Qs = G + "_qs";

        private const string Got = G + "_got", Teach = G + "_teach", Notes = G + "_notes", CacheTop = G + "_cache", CacheAsk = G + "_cache_ask",
            Beast = G + "_beast";

        private const string LichOthers = "sotor_mentor_lich_lq_others";

        private const int MortSignOff = 306;

        private const string IlAsk = G + "_il_ask", IlQs = G + "_il_qs", IlWhy = G + "_il_why", IlWhat = G + "_il_what", IlKill = G + "_il_kill";

        private const string LichLife = G + "_lichlife";

        private const string KMortChanged = SotorServant.KVignette + "_changed";
        private const int MortChanged = 306;

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static readonly Func<Agent> S = () => SotorServantSanctum.ServantAgent;
        private static readonly Func<Agent> M = () => SotorServantSanctum.LichAgent;
        private static readonly Func<Agent> You = () => Agent.Main;

        private static readonly Func<Agent> C = () => SotorCalibanSanctum.CalibanAgent;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static bool InSanctum => SotorServantSanctum.Current != null && !SotorMythicBaseMission.PreviewNow
                                         && Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>() != null;

        private static bool ServantTalk()
        {
            Agent servant = SotorServantSanctum.ServantAgent;
            return servant != null && InSanctum && (object)Opened == servant;
        }

        private static bool LichTalk() => InSanctum && CharacterObject.OneToOneConversationCharacter?.StringId == SotorMentorDialogs.LichId;

        private static bool ClaimTalk()
        {
            if (CharacterObject.OneToOneConversationCharacter?.StringId != SotorServant.Id) return false;
            Mission m = Mission.Current;
            return m != null && (m.GetMissionBehavior<SandBox.Missions.MissionLogics.Hideout.HideoutMissionController>() != null
                                 || m.GetMissionBehavior<SandBox.Missions.MissionLogics.Hideout.HideoutAmbushMissionController>() != null);
        }

        private static bool Is(IAgent a, Agent who) => who != null && (object)a == who;

        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static bool Lich => B != null && B.Path == SotorPath.Lich;
        private static bool Risen => Lich && B.Step == SotorPathStep.Risen;
        private static bool Accepted => Lich && B.Step == SotorPathStep.Accepted;
        private static bool AtStage(int stage) => Accepted && B.Stage == stage;
        private static int Owed => B?.Get(SotorMythicPathBehavior.KIntroOwed) ?? 0;
        private static int Rec(string key) => SotorServant.Get(key);

        private static bool AfterReveal => Accepted && ((B.Stage == SotorMythicPathBehavior.LichPhylactery && B.PhylStep >= SotorMythicPathBehavior.PhylShown)
                                                        || B.Stage >= SotorMythicPathBehavior.LichSpouse);

        private static bool BookClubHere => SotorLichDialogs.BookClubVisitor != null;

        private static bool LesserLich => SotorServantInterlude.Ending == SotorServantInterlude.EndRisen;

        private static bool ServantChanged
        {
            get
            {
                int end = SotorServantInterlude.Ending;
                return end == SotorServantInterlude.EndKilled || end == SotorServantInterlude.EndRaisedPlain
                       || end == SotorServantInterlude.EndAltar || end == SotorServantInterlude.EndRisen;
            }
        }

        private static bool MeetingDue => AtStage(SotorMythicPathBehavior.LichTomes) && Owed == SotorMythicPathBehavior.LichTomes
                                          && !B.AwaitingHello && Rec(SotorServant.KMeeting) == 0 && SotorServantSanctum.LichNear;

        private static bool Visit(out SotorServantSanctum v)
        {
            v = SotorServantSanctum.Current;
            return v != null;
        }

        private static bool OpenerFree => Visit(out var v) && !v.OpenerSaid;

        private static void OpenerUsed()
        {
            if (Visit(out var v)) v.OpenerSaid = true;
        }

        private static readonly HashSet<string> _asked = new HashSet<string>();
        private static Agent _lastSpeaker;
        private static string _stageKey;

        private static bool Begin()
        {
            _asked.Clear();
            _lastSpeaker = null;
            _shopRoll = MBRandom.RandomInt(3) == 0;
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);
            }
            catch { }
            return true;
        }

        internal static void OnTalkEnded()
        {
            _asked.Clear();
            _lastSpeaker = null;
            _stageKey = null;
            _bonesLine = -1;
        }

        private static bool Join(Func<Agent> who)
        {
            var cm = Campaign.Current?.ConversationManager;
            Agent a = who?.Invoke();
            if (cm == null || a == null || !a.IsActive()) return true;
            try
            {
                if (!cm.ConversationAgents.Any(c => (object)c == a)) cm.AddConversationAgents(new IAgent[] { a }, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private static readonly Dictionary<string, string> Parent = new Dictionary<string, string>();
        private static readonly Dictionary<string, List<(string key, Func<bool> only)>> Keys = new Dictionary<string, List<(string, Func<bool>)>>();

        private static bool HasLeft(string hub)
        {
            if (!Keys.TryGetValue(hub, out var keys)) return true;
            foreach (var (key, only) in keys)
                if (!_asked.Contains(key) && (only == null || only())) return true;
            return false;
        }

        private static string Landing(string hub)
        {
            while (!HasLeft(hub) && Parent.TryGetValue(hub, out var up)) hub = up;
            return hub;
        }

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker = null,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null,
            int priority = P, Func<Agent> to = null)
        {
            ConversationSentence.OnConditionDelegate chosen = () =>
            {
                if (condition != null && !condition()) return false;
                _lastSpeaker = speaker?.Invoke();
                return true;
            };
            string body = text.StartsWith("{", StringComparison.Ordinal) ? text : SotorText.Get(text);
            var line = s.AddDialogLine(G + "_" + id, input, output, body, chosen, consequence, priority);
            if (line == null || speaker == null) return;
            line.IsSpeaker = a => Is(a, speaker());
            line.IsListener = a =>
            {
                Agent t = to?.Invoke();
                return t != null ? Is(a, t) : IsPlayer(a);
            };
        }

        private static void Run(CampaignGameStarter s, string key, string input, string output, ConversationSentence.OnConditionDelegate condition,
            ConversationSentence.OnConsequenceDelegate consequence, int priority, params (Func<Agent> who, Func<Agent> to, string text)[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string from = i == 0 ? input : G + "_" + key + "_" + i;
                string next = i == lines.Length - 1 ? output : G + "_" + key + "_" + (i + 1);
                Say(s, key + "_l" + i, from, next, lines[i].text, lines[i].who, i == 0 ? condition : null,
                    i == lines.Length - 1 ? consequence : null, i == 0 ? priority : P, lines[i].to);
            }
        }

        private static void Opt(CampaignGameStarter s, string id, string input, string output, string text,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = 100)
        {
            ConversationSentence.OnConsequenceDelegate chose = () =>
            {
                _lastSpeaker = null;
                consequence?.Invoke();
            };

            string body = text.StartsWith("{", StringComparison.Ordinal) ? text : SotorText.Get(text);
            var line = s.AddPlayerLine(G + "_" + id, input, output, body, condition, chose, priority);
            if (line != null) line.IsListener = a => Is(a, _lastSpeaker ?? Opened as Agent);
        }

        private static void Ask(CampaignGameStarter s, string id, string input, string output, string text, Func<bool> only = null, int priority = 100,
            Action picked = null)
        {
            if (!Keys.TryGetValue(input, out var list)) Keys[input] = list = new List<(string, Func<bool>)>();
            list.Add((id, only));
            Opt(s, id, input, output, text, () => !_asked.Contains(id) && (only == null || only()), () =>
            {
                _asked.Add(id);
                picked?.Invoke();
            }, priority);
        }

        private static void KeepOpen(string hub, string key, Func<bool> only)
        {
            if (!Keys.TryGetValue(hub, out var list)) Keys[hub] = list = new List<(string, Func<bool>)>();
            list.Add((key, only));
        }

        private static void Land(CampaignGameStarter s, string id, string input, string hub, string text, Func<Agent> speaker,
            ConversationSentence.OnConditionDelegate ready = null, ConversationSentence.OnConsequenceDelegate consequence = null, Func<Agent> to = null,
            int priority = P)
        {
            string at = hub;
            for (int i = 0; ; i++)
            {
                string target = at;
                Say(s, id + "_to" + i, input, target, text, speaker, () => (ready == null || ready()) && Landing(hub) == target, consequence, priority, to);
                if (!Parent.TryGetValue(at, out var up)) break;
                at = up;
            }
        }

        private static readonly Dictionary<string, string> ReagentWord = new Dictionary<string, string>
        {
            [SotorPhylactery.KBlood] = "blood", [SotorPhylactery.KDust] = "dust", [SotorPhylactery.KGems] = "gems",
            [SotorPhylactery.KAmber] = "amber", [SotorPhylactery.KWater] = "water",
        };

        private static string ShortestReagent()
        {
            var b = B;
            if (b == null) return null;
            string best = null;
            int most = 0;
            foreach (var (key, itemId, target) in SotorPhylactery.Reagents)
            {

                if (key == SotorPhylactery.KBlood) continue;
                int missing = target - SotorPhylactery.Held(b, key, itemId);
                if (missing > most)
                {
                    most = missing;
                    best = key;
                }
            }
            return best;
        }

        private static bool ReagentShort() => ShortestReagent() != null;

        private static bool SetReagent()
        {
            string key = ShortestReagent();
            if (key == null || !ReagentWord.TryGetValue(key, out string word)) return false;
            MBTextManager.SetTextVariable("REAGENT", SotorText.GetObject("sotor_servant_reagent_" + word));
            MBTextManager.SetTextVariable("TERRAIN", SotorText.GetObject("sotor_servant_terrain_" + word));
            return true;
        }

        private static readonly Dictionary<string, string[]> StageLines = new Dictionary<string, string[]>
        {
            ["s4"] = new[] { "sotor_servant_rival_1", "sotor_servant_rival_2", "sotor_servant_rival_3" },
            ["chapter"] = new[] { "sotor_servant_wait_2" },
            ["cram"] = new[] { "sotor_servant_cram_1" },
            ["reveal"] = new[] { "sotor_servant_s5_reveal" },

            ["finish"] = new[] { "sotor_servant_s5_wait" },
            ["s6"] = new[] { "sotor_servant_s6_1" },
            ["s7wed"] = new[] { "sotor_servant_s6_after_wed" },
            ["s7kill"] = new[] { "sotor_servant_s6_after_kill" },
            ["club"] = new[] { "sotor_servant_bc_2" },
            ["gmwon"] = new[] { "sotor_servant_gm_after_won" },
            ["gmlost"] = new[] { "sotor_servant_gm_after_lost" },
            ["gmnever"] = new[] { "sotor_servant_gm_never" },
            ["afterclub"] = new[] { "sotor_servant_bc_after", "sotor_servant_risen_wait_2" },
            ["riswait"] = new[] { "sotor_servant_risen_wait" },
        };

        private static string StageGroup()
        {
            var b = B;
            if (b == null || !Lich) return null;
            if (Risen)
            {
                if (b.Get(SotorMythicPathBehavior.KAwake) == 0) return null;
                if (BookClubHere) return "club";
                int gm = b.Get(SotorMythicPathBehavior.KGravemootDone);
                if (gm == 1) return "gmwon";
                if (gm > 1) return "gmlost";
                if (b.Get(SotorGravemootInvitation.KInvite) == SotorGravemootInvitation.Failed) return "gmnever";
                if (b.Get(SotorMythicPathBehavior.KVisitorMet) > 0 && !SotorMythicBaseMission.VisitorStillHere) return "afterclub";
                if (!SotorRivalLich.IsWon) return "riswait";
                return null;
            }
            if (!Accepted) return null;
            switch (b.Stage)
            {
                case SotorMythicPathBehavior.LichTomes: return "s4";
                case SotorMythicPathBehavior.LichPhylactery:
                    if (b.PhylReading || b.PhylExtensionDue) return "chapter";
                    if (b.PhylCramming) return "cram";
                    if (b.PhylStep >= SotorMythicPathBehavior.PhylGather) return "reveal";
                    return null;
                case SotorMythicPathBehavior.LichSpouse: return b.PhylacteryFinished ? "s6" : "finish";
                case SotorMythicPathBehavior.LichAscension: return b.Get(SotorMythicPathBehavior.KSpouseNoWedding) > 0 ? "s7kill" : "s7wed";
                default: return null;
            }
        }

        private static bool StageLineDue()
        {
            _stageKey = null;

            string group = StageGroup();
            if (group == null || !StageLines.TryGetValue(group, out var lines)) return false;
            int said = Rec(SotorServant.KStageLine + group);
            if (said >= lines.Length) return false;
            MBTextManager.SetTextVariable("SOTOR_SRV_LINE", SotorText.GetObject(lines[said]));
            _stageKey = SotorServant.KStageLine + group;
            return true;
        }

        private static void StageLineSaid()
        {
            if (_stageKey != null) SotorServant.Set(_stageKey, Rec(_stageKey) + 1);
            _stageKey = null;
            OpenerUsed();
        }

        private static bool VignetteDue(int n, Func<bool> era) =>
            SotorServant.Yielded && OpenerFree && !BookClubHere && SotorServantSanctum.LichNear && Rec(SotorServant.KVignette + n) == 0 && era();

        private static ConversationSentence.OnConsequenceDelegate Played(int n) => () =>
        {
            SotorServant.Set(SotorServant.KVignette + n, 1);
            OpenerUsed();
        };

        private static bool V7Here() => Visit(out var v) && v.ForV7;

        private static void GmBackSaid()
        {
            SotorServant.Set(SotorServant.KGmBack, 1);
            foreach (string group in new[] { "gmwon", "gmlost" }) SotorServant.Set(SotorServant.KStageLine + group, StageLines[group].Length);
            OpenerUsed();
            SotorLog.Info("Servant: his line back from the Gravemoot he sneaked into is said.");
        }

        private static void V7Played()
        {
            SotorServant.Set(SotorServant.KVignette + 7, 1);
            OpenerUsed();
            SotorLog.Info("Servant: Mort's v7 played (the Gravemoot week).");
        }

        public static void Add(CampaignGameStarter s)
        {
            Parent.Clear();
            Keys.Clear();
            Parent[Qs] = Hub;
            Parent[Can] = Qs;
            Parent[Task4] = Can;
            Parent[Task5] = Can;
            Parent[How] = Qs;
            Parent[Altar] = How;
            Parent[Doors] = How;
            Parent[Vessel] = How;
            Parent[Self] = Qs;
            Parent[Why] = Self;
            Parent[Cage] = Self;
            Parent[MoW] = LichSq;
            Parent[MoR] = LichOthers;
            Parent[MoWC] = MoW;
            Parent[MoRC] = MoR;
            Parent[Got] = Can;
            Parent[Teach] = Can;
            Parent[Beast] = Teach;
            Parent[IlQs] = IlAsk;
            Parent[IlWhy] = IlQs;
            Parent[IlWhat] = IlQs;

            AddClaim(s);
            AddMeeting(s);
            AddOpeners(s);
            AddHub(s);
            AddRoads(s);
            AddInterlude(s);
            AddTitle(s);
            AddMort(s);
            AddWraith(s);
            SotorLog.Info("Servant: his talks are in (the claim fight, the meeting, his openers and questions, his roads, the interlude, Mort's branch, his wraith).");
        }

        private static void AddWraith(CampaignGameStarter s)
        {
            Say(s, "wraith", "start", Close, "sotor_gm_wraith", () => SotorServantSanctum.WraithAgent,
                () => SotorServantSanctum.WraithAgent != null
                      && (object)Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault() == SotorServantSanctum.WraithAgent,
                null, P + 60);
        }

        private static void AddClaim(CampaignGameStarter s)
        {
            Say(s, "claim_meet", "start", G + "_claim_duel", "sotor_servant_claim_meet", null, ClaimTalk);

            Say(s, "claim_duel", G + "_claim_duel", "sotor_barrow_boss_choice", "sotor_servant_claim_boss");
        }

        private static void MeetingDone()
        {

            SotorServant.MarkYielded("the meeting with the Ancient Lich");
            SotorServant.Set(SotorServant.KMeeting, 1);
            B?.SetValue(SotorMythicPathBehavior.KIntroOwed, 0);
            B?.RefreshQuest();
            SotorLichDialogs.MarkIntroTalk();
            SotorLog.Info("Servant: the meeting with the Ancient Lich is heard; stage 4 is set out.");
        }

        private static void AddMeeting(CampaignGameStarter s)
        {
            var lines = new (Func<Agent> who, Func<Agent> to, string text)[]
            {
                (M, You, "sotor_myth_lich_q4_1"), (S, M, "sotor_servant_meet_1"), (M, S, "sotor_servant_meet_2"),
                (S, M, "sotor_servant_meet_3"), (M, S, "sotor_servant_meet_4"), (S, You, "sotor_servant_meet_5"),
                (M, You, "sotor_myth_lich_q4_2"), (M, You, "sotor_myth_lich_q4_3"), (M, You, "sotor_myth_lich_q4_3b"),
                (M, You, "sotor_myth_lich_q4_4"), (M, You, "sotor_myth_lich_q4_4b"),
            };

            Run(s, "meet", "start", LichWait, () => LichTalk() && MeetingDue && Begin() && Join(S), MeetingDone, MortMeeting, lines);

            Run(s, "meetsv", "start", LichOk, () => ServantTalk() && MeetingDue && Begin() && Join(M), MeetingDone, P + 30, lines);

            Run(s, "firstsight", "start", G + "_hub",
                () => ServantTalk() && Accepted && B.Stage >= SotorMythicPathBehavior.LichTomes && Owed != SotorMythicPathBehavior.LichTomes
                      && Rec(SotorServant.KMeeting) == 0 && SotorServantSanctum.LichNear && Begin() && Join(M),
                () =>
                {
                    SotorServant.MarkYielded("first sight, Mort's previous tenant");
                    SotorServant.Set(SotorServant.KMeeting, 1);
                }, P + 27,
                (M, S, "sotor_servant_meet_2"), (S, M, "sotor_servant_meet_3"), (M, S, "sotor_servant_meet_4"), (S, You, "sotor_servant_meet_5"));
        }

        private const string BonesHub = G + "_bones";
        private const int BonesLines = 4;
        private static int _bonesLine = -1, _bonesLast = -1;

        private static bool Bones => SotorServantInterlude.ServantMortal && SotorServant.CompanionAtBroom;

        private static int BonesPick()
        {
            if (_bonesLine < 0)
            {
                int r = MBRandom.RandomInt(_bonesLast < 0 ? BonesLines : BonesLines - 1);
                if (_bonesLast >= 0 && r >= _bonesLast) r++;
                _bonesLine = r;
            }
            return _bonesLine;
        }

        private static void AddBones(CampaignGameStarter s)
        {
            for (int i = 0; i < BonesLines; i++)
            {
                int n = i;
                Say(s, "bones_" + (n + 1), "start", BonesHub, "sotor_servant_bones_" + (n + 1), S,
                    () => ServantTalk() && Bones && SotorServantRoads.ShopOpen && BonesPick() == n && Begin(), () => _bonesLast = n, P + 26);
                Say(s, "bones_x" + (n + 1), "start", Close, "sotor_servant_bones_" + (n + 1), S,
                    () => ServantTalk() && Bones && !SotorServantRoads.ShopOpen && BonesPick() == n && Begin(), () => _bonesLast = n, P + 26);
            }
            Opt(s, "bones_p_shop", BonesHub, ShopGo, "sotor_servant_p_shop", null, null, 101);
            Opt(s, "bones_p_bye", BonesHub, Close, "sotor_servant_p_bye", null, null, 99);
        }

        private static void AddOpeners(CampaignGameStarter s)
        {
            AddBones(s);

            Say(s, "ack", "start", Hub, "sotor_servant_ack", S, () => ServantTalk() && Risen && !LesserLich && Rec(SotorServant.KAck) == 0 && Begin(),
                () =>
                {
                    SotorServant.Set(SotorServant.KAck, 1);
                    SotorServant.Set(SotorServant.KDeathsSeen, B?.Get(SotorMythicPathBehavior.KLichDeaths) ?? 0);
                    SotorServant.MarkYielded("risen, first sight");
                }, P + 26);

            for (int i = 0; i < 3; i++)
            {
                int n = i;
                Say(s, "died_" + (n + 1), "start", Hub, "sotor_servant_died_" + (n + 1), S,
                    () => ServantTalk() && Risen && (B?.Get(SotorMythicPathBehavior.KLichDeaths) ?? 0) > Rec(SotorServant.KDeathsSeen)
                          && (n < 2 ? Rec(SotorServant.KDiedLines) == n : Rec(SotorServant.KDiedLines) >= 2) && Begin(),
                    () =>
                    {
                        SotorServant.Set(SotorServant.KDeathsSeen, B?.Get(SotorMythicPathBehavior.KLichDeaths) ?? 0);
                        SotorServant.Set(SotorServant.KDiedLines, Rec(SotorServant.KDiedLines) + 1);
                    }, P + 25);
            }

            Say(s, "meet_6", "start", Hub, "sotor_servant_meet_6", S,
                () => ServantTalk() && AtStage(SotorMythicPathBehavior.LichTomes) && Owed != SotorMythicPathBehavior.LichTomes
                      && Rec(SotorServant.KMeeting) > 0 && Rec(SotorServant.KMeet6) == 0 && Begin(),
                () => SotorServant.Set(SotorServant.KMeet6, 1), P + 24);

            Say(s, "sweep_1", "start", Hub, "sotor_caliban_sv_sweep_1", S,
                () => ServantTalk() && SotorCaliban.SweepLineDue && SotorCaliban.Get(SotorCaliban.KSweeps) <= 1 && Begin(),
                () => { SotorCaliban.SweepSaid(); OpenerUsed(); }, P + 23);
            Say(s, "sweep_2", "start", Hub, "sotor_caliban_sv_sweep_2", S,
                () => ServantTalk() && SotorCaliban.SweepLineDue && SotorCaliban.Get(SotorCaliban.KSweeps) > 1 && Begin() && SotorCaliban.SetLordName(),
                () => { SotorCaliban.SweepSaid(); OpenerUsed(); }, P + 23);
            Run(s, "m_remains", "start", Hub,
                () => ServantTalk() && SotorCaliban.MortRemainsDue && SotorServantSanctum.LichNear && OpenerFree && Begin() && Join(M),
                () => { SotorCaliban.MortRemainsSaid(); OpenerUsed(); }, P + 22,
                (M, S, "sotor_caliban_m_remains"));
            Say(s, "sv_name", "start", Hub, "sotor_caliban_sv_name", S,
                () => ServantTalk() && SotorServant.CalibanNamed && SotorCaliban.Get(SotorCaliban.KSvName) == 0 && OpenerFree && Begin(),
                () => { SotorCaliban.Set(SotorCaliban.KSvName, 1); OpenerUsed(); }, P + 21);
            AddVignettes(s);

            Run(s, "gm_back_m", "start", Hub, () => ServantTalk() && OpenerFree && SotorServant.GmBackDue && SotorServantSanctum.LichNear && Begin() && Join(M),
                GmBackSaid, P + 17,
                (S, You, "sotor_gm_srv_back"), (M, S, "sotor_gm_srv_back_m"));
            Say(s, "gm_back", "start", Hub, "sotor_gm_srv_back", S, () => ServantTalk() && OpenerFree && SotorServant.GmBackDue && Begin(), GmBackSaid, P + 16);

            Say(s, "lair_1", "start", G + "_lair_p", "sotor_servant_lair_1", S,
                () => ServantTalk() && OpenerFree && SotorServant.LairDue && Begin(),
                () => { SotorServant.LairSaid("the Sanctum"); OpenerUsed(); }, P + 14);
            Opt(s, "p_lair", G + "_lair_p", G + "_lair_2", "sotor_servant_p_lair", null, null, 101);
            Say(s, "lair_2", G + "_lair_2", Hub, "sotor_servant_lair_2", S);
            Opt(s, "lair_back", G + "_lair_p", Close, "sotor_servant_p_back", null, null, 90);

            Say(s, "stage_line", "start", Hub, LineVar, S, () => ServantTalk() && OpenerFree && StageLineDue() && Begin(),
                () =>
                {
                    StageLineSaid();
                    SotorServant.MarkYielded("first sight");
                }, P + 12);
            Say(s, "hello_risen", "start", Hub, "sotor_servant_hello_risen", S, () => ServantTalk() && Risen && Begin(), null, P + 11);
            Say(s, "hello", "start", Hub, "sotor_servant_hello", S, () => ServantTalk() && Begin(),
                () => SotorServant.MarkYielded("first sight"), P + 10);
        }

        private static void AddVignettes(CampaignGameStarter s)
        {

            Run(s, "v7", "start", Close, () => ServantTalk() && V7Here() && SotorServantInterlude.Ending == SotorServantInterlude.EndRisen
                                             && VignetteDue(7, () => Risen) && Begin() && Join(M),
                V7Played, P + 27,
                (M, S, "sotor_servant_v7_1"), (S, M, "sotor_servant_v7_2"), (M, S, "sotor_servant_v7_3"), (S, M, "sotor_servant_v7_4"));
            Run(s, "v7k", "start", Close, () => ServantTalk() && V7Here() && SotorServantInterlude.Ending != SotorServantInterlude.EndRisen
                                              && VignetteDue(7, () => Risen) && Begin() && Join(M),
                V7Played, P + 27,
                (M, S, "sotor_servant_v7_1k"), (S, M, "sotor_servant_v7_2"), (M, S, "sotor_servant_v7_3"), (S, M, "sotor_servant_v7_4"));
            Run(s, "v1", "start", Hub, () => ServantTalk() && VignetteDue(1, () => AtStage(SotorMythicPathBehavior.LichTomes)) && Begin() && Join(M),
                Played(1), P + 20,
                (M, S, "sotor_servant_v1_1"), (S, M, "sotor_servant_v1_2"), (M, S, "sotor_servant_v1_3"));
            Run(s, "v2", "start", Hub, () => ServantTalk() && VignetteDue(2, () => AtStage(SotorMythicPathBehavior.LichPhylactery) && (B.PhylReading || B.PhylExtensionDue))
                                             && Begin() && Join(M),
                Played(2), P + 19,
                (M, S, "sotor_servant_v2_1"), (S, M, "sotor_servant_v2_2"), (M, S, "sotor_servant_v2_3"));
            Run(s, "v3", "start", Hub, () => ServantTalk() && VignetteDue(3, () => AtStage(SotorMythicPathBehavior.LichPhylactery) && B.PhylGathering)
                                             && Begin() && Join(M),
                Played(3), P + 18,
                (M, S, "sotor_servant_v3_1"), (S, M, "sotor_servant_v3_2"), (M, S, "sotor_servant_v3_3"));
            Run(s, "v4", "start", Hub, () => ServantTalk() && VignetteDue(4, () => AtStage(SotorMythicPathBehavior.LichSpouse)) && Begin() && Join(M),
                Played(4), P + 17,
                (M, S, "sotor_servant_v4_1"), (S, M, "sotor_servant_v4_2"), (M, S, "sotor_servant_v4_3"));

            Run(s, "v6", "start", Hub, () => ServantTalk() && VignetteDue(6, () => Risen && !LesserLich && B.Get(SotorMythicPathBehavior.KAwake) > 0) && Begin() && Join(M),
                Played(6), P + 16,
                (M, S, "sotor_servant_v6_1"), (S, You, "sotor_servant_v6_2"));
            Run(s, "v8", "start", Hub, () => ServantTalk() && VignetteDue(8, () => Risen && SotorRivalLich.IsHunting) && Begin() && Join(M),
                Played(8), P + 15,
                (M, S, "sotor_servant_v8_1"), (S, M, "sotor_servant_v8_2"), (M, S, "sotor_servant_v8_3"));
        }

        private static void AddHub(CampaignGameStarter s)
        {

            Opt(s, "p_qs", Hub, G + "_qs_a", "sotor_servant_p_questions", null, null, 105);
            Say(s, "qs_a", G + "_qs_a", Qs, "sotor_servant_a_questions", S);
            Opt(s, "p_can", Qs, G + "_can_a", "sotor_servant_p_can", () => AdviceOffered(), () => _asked.Clear(), 104);

            Say(s, "can_a", G + "_can_a", Can, "sotor_servant_a_can", S, () => !LesserLich);
            Say(s, "can_a_lich", G + "_can_a", Can, "sotor_servant_lich_can", S, () => LesserLich);
            Opt(s, "p_how", Qs, G + "_how_a", "sotor_servant_p_sanctum", null, () => _asked.Clear(), 103);
            Say(s, "how_a", G + "_how_a", How, "sotor_servant_a_sanctum", S);
            Opt(s, "p_self", Qs, G + "_self_a", "sotor_servant_p_self", null, () => _asked.Clear(), 102);
            Say(s, "self_a", G + "_self_a", Self, "sotor_servant_a_self", S);
            Opt(s, "qs_back", Qs, Qs + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "qs_back_npc", Qs + "_back_npc", Hub, "sotor_servant_back", S);

            Opt(s, "p_hub_teach", Hub, G + "_hub_teach_a", "sotor_servant_p_teach_hub",
                () => Rec(SotorServantRoads.KTeachAsked) > 0 && SotorServantRoads.TeachOffered && SotorServantRoads.AnyToTeach,
                () => _asked.Clear(), 101);
            Say(s, "hub_teach_a", G + "_hub_teach_a", Teach, "sotor_servant_a_teach_again", S, null, null, P - 1);
            Opt(s, "p_hub_barrow", Hub, G + "_hub_barrow_a", "sotor_servant_p_barrow",
                () => Rec(SotorServantRoads.KTipAsked) > 0 && SotorServantRoads.TipsOffered, SotorServantRoads.AskTip, 100);
            Land(s, "hub_barrow_new_1", G + "_hub_barrow_a", Hub, "sotor_servant_barrow_new_1", S,
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.New && SotorServantRoads.TipHoard);
            Land(s, "hub_barrow_new_2", G + "_hub_barrow_a", Hub, "sotor_servant_barrow_new_2", S,
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.New && !SotorServantRoads.TipHoard);
            Land(s, "hub_barrow_standing", G + "_hub_barrow_a", Hub, "sotor_servant_barrow_standing", S, () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.Standing);
            Land(s, "hub_barrow_none", G + "_hub_barrow_a", Hub, "sotor_servant_barrow_none", S, () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.None);
            Opt(s, "p_hub_shop", Hub, ShopGo, "sotor_servant_p_shop",
                () => SotorServantRoads.ShopOpen && Rec(SotorServantRoads.KShopMort) > 0, null, 100);

            Opt(s, "p_release", Hub, G + "_release_a", "sotor_servant_p_release", () => SotorServantCompanion.ReleaseOfferDue,
                SotorServantCompanion.ReleaseOffered, 100);
            Say(s, "release_a", G + "_release_a", G + "_release_b", "sotor_servant_release", S);
            Say(s, "release_b", G + "_release_b", Hub, "sotor_servant_release_2", S);
            Opt(s, "p_bye", Hub, G + "_bye_a", "sotor_servant_p_bye", null, null, 99);
            Say(s, "bye_a", G + "_bye_a", Close, "sotor_servant_bye", S);

            Ask(s, "q_task", Can, G + "_task_a", "sotor_servant_p_task", AdviceOffered, 103);
            Say(s, "task_s4", G + "_task_a", Task4, "sotor_servant_task_s4", S, () => AtStage(SotorMythicPathBehavior.LichTomes));
            Say(s, "task_s5", G + "_task_a", Task5, "sotor_servant_task_s5", S, () => AtStage(SotorMythicPathBehavior.LichPhylactery));
            Land(s, "task_s6", G + "_task_a", Can, "sotor_servant_task_s6", S, () => AtStage(SotorMythicPathBehavior.LichSpouse));
            Land(s, "task_s7", G + "_task_a", Can, "sotor_servant_task_s7", S, () => AtStage(SotorMythicPathBehavior.LichAscension));
            Land(s, "task_none", G + "_task_a", Can, "sotor_servant_task_none", S, () => Risen);
            Opt(s, "can_back", Can, Can + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "can_back_npc", Can + "_back_npc", Qs, "sotor_servant_back", S);

            Ask(s, "q_enchants", Task4, G + "_enchants_a", "sotor_servant_p_hint_enchants", null, 102);
            Land(s, "enchants_a", G + "_enchants_a", Task4, "sotor_servant_a_hint_enchants", S);
            Ask(s, "q_scrolls", Task4, G + "_scrolls_a", "sotor_servant_p_hint_scrolls", null, 101);
            Land(s, "scrolls_a", G + "_scrolls_a", Task4, "sotor_servant_a_hint_scrolls", S);

            Say(s, "scrolls_notes", G + "_scrolls_a", G + "_scrolls_notes_2", "sotor_servant_a_hint_scrolls", S,
                () => (SotorServantRoads.NotesOfferDue || SotorServantRoads.NotesOpen) && SotorServantRoads.SetNotesPlace(), null, P + 1);

            Say(s, "scrolls_notes_2", G + "_scrolls_notes_2", Notes, "sotor_servant_q_notes_hint", S, null, SotorServantRoads.ShowNotesBarrow);
            Opt(s, "task4_back", Task4, Task4 + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "task4_back_npc", Task4 + "_back_npc", Can, "sotor_servant_back", S);

            Ask(s, "q_items", Task5, G + "_items_a", "sotor_servant_p_hint_items", null, 103);
            Land(s, "items_a", G + "_items_a", Task5, "sotor_servant_a_hint_items", S);
            Ask(s, "q_reagents", Task5, G + "_reagents_a", "sotor_servant_p_hint_reagents", ReagentShort, 102);
            Land(s, "reagents_a", G + "_reagents_a", Task5, "sotor_servant_a_hint_reagents", S, SetReagent);
            Ask(s, "q_dragon", Task5, G + "_dragon_a", "sotor_servant_p_hint_dragon", null, 101);
            Land(s, "dragon_a", G + "_dragon_a", Task5, "sotor_caliban_sv_dragon", S);
            Opt(s, "task5_back", Task5, Task5 + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "task5_back_npc", Task5 + "_back_npc", Can, "sotor_servant_back", S);

            Ask(s, "q_dead", How, G + "_dead_a", "sotor_servant_p_dead", null, 104);
            Say(s, "dead_a", G + "_dead_a", G + "_dead_b", "sotor_servant_a_dead_1", S);
            Land(s, "dead_b", G + "_dead_b", How, "sotor_servant_a_dead_2", S);
            Ask(s, "q_altar", How, G + "_altar_a", "sotor_servant_p_altar", null, 103);
            Say(s, "altar_a", G + "_altar_a", G + "_altar_b", "sotor_servant_a_altar_1", S);
            Land(s, "altar_b", G + "_altar_b", Altar, "sotor_servant_a_altar_2", S);
            Ask(s, "q_doors", How, G + "_doors_a", "sotor_servant_p_doors", () => !Risen && !AfterReveal, 102);
            Say(s, "doors_a", G + "_doors_a", G + "_doors_b", "sotor_servant_a_doors_1", S);
            Land(s, "doors_b", G + "_doors_b", Doors, "sotor_servant_a_doors_2", S);
            Ask(s, "q_vessel", How, G + "_vessel_a", "sotor_servant_p_vessel", () => !Risen && AfterReveal, 102);
            Land(s, "vessel_a", G + "_vessel_a", How, "sotor_servant_a_vessel", S);
            Ask(s, "q_doors_risen", How, G + "_doors_risen_a", "sotor_servant_p_doors", () => Risen, 102);
            Land(s, "doors_risen_a", G + "_doors_risen_a", How, "sotor_servant_a_doors_risen", S);
            Opt(s, "how_back", How, How + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "how_back_npc", How + "_back_npc", Qs, "sotor_servant_back", S);
            Ask(s, "q_prisoners", Altar, G + "_prisoners_a", "sotor_servant_p_prisoners", null, 103);
            Land(s, "prisoners_a", G + "_prisoners_a", Altar, "sotor_servant_a_prisoners", S);
            Ask(s, "q_lords", Altar, G + "_lords_a", "sotor_servant_p_lords", null, 102);
            Land(s, "lords_a", G + "_lords_a", Altar, "sotor_servant_a_lords", S);
            Opt(s, "altar_back", Altar, Altar + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "altar_back_npc", Altar + "_back_npc", How, "sotor_servant_back", S);

            Ask(s, "q_hint", Doors, G + "_hint_a", "sotor_servant_p_doors_hint", null, 103);
            Say(s, "hint_a", G + "_hint_a", Riddle, "sotor_servant_a_doors_hint", S);
            Opt(s, "riddle_yes", Riddle, G + "_riddle_yes_a", "sotor_servant_p_riddle_yes", null, null, 101);
            Land(s, "riddle_yes_a", G + "_riddle_yes_a", Doors, "sotor_servant_a_riddle_yes", S);
            Opt(s, "riddle_no", Riddle, G + "_riddle_no_a", "sotor_servant_p_riddle_no", null, null, 100);
            Land(s, "riddle_no_a", G + "_riddle_no_a", Doors, "sotor_servant_a_riddle_no", S);
            Opt(s, "doors_back", Doors, Doors + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "doors_back_npc", Doors + "_back_npc", How, "sotor_servant_back", S);

            Ask(s, "q_name", Self, G + "_name_a", "sotor_servant_p_name", null, 104);
            Say(s, "name_a", G + "_name_a", G + "_name_m", "sotor_servant_a_name", S, () => SotorServantSanctum.LichNear && Join(M), null, P + 2);
            Say(s, "name_m", G + "_name_m", G + "_name_coming", "sotor_servant_a_name_mort", M, null, null, P, S);
            Land(s, "name_coming", G + "_name_coming", Self, "sotor_servant_a_name_coming", S, null, null, M);
            Say(s, "name_c", G + "_name_a", G + "_name_c", "sotor_servant_a_name", S, () => C() != null && Join(C), null, P + 1);
            Land(s, "name_cl", G + "_name_c", Self, "sotor_servant_a_name_cage", C, null, null, S);
            Land(s, "name_alone", G + "_name_a", Self, "sotor_servant_a_name", S, null, () => CageShout());

            Ask(s, "q_why", Self, G + "_why_a", "sotor_servant_p_why", () => !LesserLich, 103);
            Land(s, "why_a", G + "_why_a", Why, "sotor_servant_a_why", S);

            Ask(s, "q_lichlife", Self, G + "_lichlife_a", "sotor_servant_lich_p_how", () => LesserLich, 103);
            Say(s, "lichlife_a", G + "_lichlife_a", LichLife, "sotor_servant_lich_how", S);
            Opt(s, "lichlife_yes", LichLife, G + "_lichlife_yes_a", "sotor_servant_p_riddle_yes", null, null, 101);
            Say(s, "lichlife_yes_a", G + "_lichlife_yes_a", G + "_lichlife_miss", "sotor_servant_lich_yes", S);
            Opt(s, "lichlife_no", LichLife, G + "_lichlife_no_a", "sotor_servant_p_riddle_no", null, null, 100);
            Say(s, "lichlife_no_a", G + "_lichlife_no_a", G + "_lichlife_miss", "sotor_servant_lich_no", S);
            Land(s, "lichlife_miss", G + "_lichlife_miss", Self, "sotor_servant_lich_miss", S);
            Ask(s, "q_cage", Self, G + "_cage_a", "sotor_caliban_sv_p_intro", () => SotorServant.CalibanInSanctum, 102);
            Land(s, "cage_a", G + "_cage_a", Cage, "sotor_caliban_sv_intro", S);
            Opt(s, "self_back", Self, Self + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "self_back_npc", Self + "_back_npc", Qs, "sotor_servant_back", S);
            Ask(s, "q_lost", Why, G + "_lost_a", "sotor_servant_p_lost", null, 103);
            Land(s, "lost_a", G + "_lost_a", Why, "sotor_servant_a_lost", S);
            Ask(s, "q_promise", Why, G + "_promise_a", "sotor_servant_p_promise", null, 102);
            Land(s, "promise_a", G + "_promise_a", Why, "sotor_servant_a_promise", S);
            Ask(s, "q_liches", Why, G + "_liches_a", "sotor_servant_p_liches", null, 101);
            Land(s, "liches_risen_a", G + "_liches_a", Why, "sotor_servant_a_liches_risen", S, () => Risen);
            Land(s, "liches_a", G + "_liches_a", Why, "sotor_servant_a_liches", S, () => !Risen);
            Opt(s, "why_back", Why, Why + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "why_back_npc", Why + "_back_npc", Self, "sotor_servant_back", S);
            Ask(s, "q_cwhy", Cage, G + "_cwhy_a", "sotor_caliban_sv_p_why", null, 103);
            Land(s, "cwhy_a", G + "_cwhy_a", Cage, "sotor_caliban_sv_why", S);
            Ask(s, "q_cmade", Cage, G + "_cmade_a", "sotor_caliban_sv_p_cage", null, 102);
            Land(s, "cmade_a", G + "_cmade_a", Cage, "sotor_caliban_sv_cage", S);
            Opt(s, "cage_back", Cage, Cage + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "cage_back_npc", Cage + "_back_npc", Self, "sotor_servant_back", S);
        }

        private static bool GotAny() => SotorServantRoads.NotesOpen || SotorServantRoads.CacheOpen || SotorServantRoads.TipsOffered
                                        || SotorServantRoads.ShopOpen || SotorServantInterlude.FetchingOpen;

        private static bool SetLine(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            MBTextManager.SetTextVariable("SOTOR_SRV_LINE", SotorText.GetObject(id));
            return true;
        }

        private static bool NotesBossTalk()
        {
            if (!SotorRogueNecromancer.Is(CharacterObject.OneToOneConversationCharacter)) return false;
            var s = TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.EncounteredParty?.Settlement ?? TaleWorlds.CampaignSystem.Settlements.Settlement.CurrentSettlement;
            if (!SotorServantRoads.IsNotesBarrow(s)) return false;
            Mission m = Mission.Current;
            return m != null && (m.GetMissionBehavior<SandBox.Missions.MissionLogics.Hideout.HideoutMissionController>() != null
                                 || m.GetMissionBehavior<SandBox.Missions.MissionLogics.Hideout.HideoutAmbushMissionController>() != null);
        }

        private static bool _shopRoll;

        private const string ShopGo = G + "_shop_go";

        private static bool ShopLineDue() => Rec(SotorServantRoads.KShopMort) == 0 || (_shopRoll && SotorServantRoads.LordKitOnShelf());

        private static void AddRoads(CampaignGameStarter s)
        {

            Say(s, "notes_offer", "start", Notes, "sotor_servant_q_notes_1", S,
                () => ServantTalk() && SotorServantRoads.NotesOfferDue && Begin() && SotorServantRoads.SetNotesPlace(),
                () => { SotorServantRoads.ShowNotesBarrow(); OpenerUsed(); }, P + 14);

            Run(s, "cache_offer", "start", CacheTop, () => ServantTalk() && SotorServantRoads.CacheOfferDue && Begin(),
                () => { SotorServantRoads.CacheOffered(); OpenerUsed(); }, P + 14,
                (S, You, "sotor_servant_q_cache_1"), (S, You, "sotor_servant_q_cache_2"), (S, You, "sotor_servant_q_cache_favor"));

            Say(s, "notes_late", "start", Hub, "sotor_servant_q_notes_late", S,
                () => ServantTalk() && OpenerFree && SotorServantRoads.NotesLateDue && Begin(),
                () => { SotorServantRoads.NotesSaid("his late line"); OpenerUsed(); }, P + 13);

            Run(s, "signoff_notes", "start", Close,
                () => LichTalk() && SotorLichDialogs.Stage4SignOffDue && SotorServantRoads.NotesWon && SotorServantSanctum.LichNear && Begin() && Join(S),
                SotorLichDialogs.SignOffStage4, MortSignOff,
                (M, You, "sotor_myth_lich_q4_6"), (M, You, "sotor_servant_q_notes_mort"), (S, You, "sotor_servant_q_notes_spine"),
                (M, S, "sotor_servant_q_notes_mort_2"), (M, You, "sotor_myth_lich_q4_6_tomorrow"));

            Ask(s, "q_got", Can, G + "_got_a", "sotor_servant_p_got", GotAny, 102);
            Say(s, "got_a", G + "_got_a", Got, "sotor_servant_a_got", S);

            Ask(s, "q_notes", Got, G + "_notes_again", "sotor_servant_p_notes", () => SotorServantRoads.NotesOpen, 104);
            Say(s, "notes_again", G + "_notes_again", Notes, "sotor_servant_q_notes_again", S, SotorServantRoads.SetNotesPlace,
                SotorServantRoads.ShowNotesBarrow);

            Ask(s, "q_cache", Got, G + "_cache_again", "sotor_servant_p_cache", () => SotorServantRoads.CacheOpen, 103);
            Say(s, "cache_again", G + "_cache_again", CacheTop, "sotor_servant_q_cache_again", S);

            Ask(s, "q_barrow", Got, G + "_barrow_a", "sotor_servant_p_barrow", () => SotorServantRoads.TipsOffered, 102, SotorServantRoads.AskTip);
            Land(s, "barrow_new_1", G + "_barrow_a", Got, "sotor_servant_barrow_new_1", S,
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.New && SotorServantRoads.TipHoard);
            Land(s, "barrow_new_2", G + "_barrow_a", Got, "sotor_servant_barrow_new_2", S,
                () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.New && !SotorServantRoads.TipHoard);
            Land(s, "barrow_standing", G + "_barrow_a", Got, "sotor_servant_barrow_standing", S, () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.Standing);
            Land(s, "barrow_none", G + "_barrow_a", Got, "sotor_servant_barrow_none", S, () => SotorServantRoads.Tip == SotorLichBarrowTips.Answer.None);

            Ask(s, "q_shop", Got, G + "_shop_a", "sotor_servant_p_shop", () => SotorServantRoads.ShopOpen && ShopLineDue(), 101);
            Say(s, "shop_first", G + "_shop_a", ShopGo, "sotor_servant_shop_open", S, () => Rec(SotorServantRoads.KShopMort) == 0,
                () => SotorServant.Set(SotorServantRoads.KShopMort, 1), P + 2);
            Say(s, "shop_lord", G + "_shop_a", ShopGo, "sotor_servant_shop_apprentice", S, null, null, P + 1);
            Opt(s, "q_shop_quiet", Got, ShopGo, "sotor_servant_p_shop", () => SotorServantRoads.ShopOpen && !ShopLineDue(), null, 101);
            Say(s, "shop_go", ShopGo, Close, "sotor_servant_shop_done", S, null, SotorServantRoads.OpenShop);

            Opt(s, "q_got_kill", Got, G + "_il_kill_a", "sotor_servant_p_ask_kill", () => SotorServantInterlude.FetchingOpen, null, 100);
            Opt(s, "got_back", Got, Got + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "got_back_npc", Got + "_back_npc", Can, "sotor_servant_back", S);

            Ask(s, "q_notes_why", Notes, G + "_notes_why_a", "sotor_servant_q_notes_p_why", null, 103);
            Land(s, "notes_why_a", G + "_notes_why_a", Notes, "sotor_servant_q_notes_2", S);
            Opt(s, "notes_ok", Notes, G + "_notes_ok_a", "sotor_servant_q_notes_p_ok", null, null, 102);
            Say(s, "notes_ok_a", G + "_notes_ok_a", Close, "sotor_servant_q_notes_ok", S, null, SotorServantRoads.TakeNotes);
            Opt(s, "notes_no", Notes, G + "_notes_no_a", "sotor_servant_q_notes_p_no", null, null, 99);
            Say(s, "notes_no_a", G + "_notes_no_a", Close, "sotor_servant_q_notes_no", S);
            KeepOpen(Notes, "notes_ok", null);

            Say(s, "notes_boss", "start", G + "_notes_duel", "sotor_servant_q_notes_boss", null, NotesBossTalk);
            Say(s, "notes_duel", G + "_notes_duel", "sotor_barrow_boss_choice", "sotor_servant_q_notes_boss_2");

            Ask(s, "cache_what", CacheTop, G + "_cache_what_a", "sotor_servant_q_cache_p_what", null, 103);
            Say(s, "cache_what_a", G + "_cache_what_a", CacheTop, "sotor_servant_q_cache_3", S);
            Opt(s, "cache_yes", CacheTop, G + "_cache_yes_a", "sotor_servant_q_cache_p_yes", null, null, 102);

            Say(s, "cache_yes_a", G + "_cache_yes_a", Close, "sotor_servant_q_cache_yes", S, null, () => { SotorServantRoads.CacheYes(); OpenerUsed(); });
            Opt(s, "cache_no", CacheTop, G + "_cache_no_a", "sotor_servant_q_cache_p_no", null, null, 101);
            Say(s, "cache_no_a", G + "_cache_no_a", Close, "sotor_servant_q_cache_no", S, null, () => { SotorServantRoads.CacheNo(); OpenerUsed(); });
            Opt(s, "cache_later", CacheTop, G + "_cache_later_a", "sotor_servant_q_cache_p_later", null, null, 90);
            Say(s, "cache_later_a", G + "_cache_later_a", Hub, "sotor_servant_q_cache_later", S);

            Ask(s, "q_teach", Can, G + "_teach_a", "sotor_servant_p_teach", () => SotorServantRoads.TeachOffered, 101,
                () => SotorServant.Set(SotorServantRoads.KTeachAsked, 1));
            Land(s, "teach_done", G + "_teach_a", Can, "sotor_servant_a_teach_done", S, () => !SotorServantRoads.AnyToTeach);
            Say(s, "teach_jab", G + "_teach_a", G + "_teach_terms", "sotor_servant_a_teach_jab", S,
                () => SotorServantRoads.AnyToTeach && Rec(SotorServantRoads.KTeachJab) == 0,
                () => SotorServant.Set(SotorServantRoads.KTeachJab, 1), P + 2);
            Say(s, "teach_terms_j", G + "_teach_terms", Teach, "sotor_servant_a_teach_terms", S);

            Say(s, "teach_terms", G + "_teach_a", Teach, "sotor_servant_a_teach_again", S, () => SotorServantRoads.AnyToTeach, null, P + 1);

            for (int i = 0; i < SotorServantRoads.TeachSlots; i++)
            {
                int slot = i;
                Opt(s, "teach_row_" + slot, Teach, G + "_teach_paid", "{SOTOR_SRV_TEACH_" + slot + "}",
                    () => SotorServantRoads.SetTeachRow(slot), () => SotorServantRoads.PickTeachRow(slot), 120 - slot);
            }
            KeepOpen(Teach, "teach_row", () => SotorServantRoads.AnyToTeach);
            Land(s, "teach_taught", G + "_teach_paid", Teach, LineVar, S, () => SotorServantRoads.SetTeachAnswer(SotorServantRoads.TeachOutcome.Taught));
            Land(s, "teach_short", G + "_teach_paid", Teach, LineVar, S, () => SotorServantRoads.SetTeachAnswer(SotorServantRoads.TeachOutcome.Short));

            Land(s, "teach_none", G + "_teach_paid", Teach, "sotor_servant_back", S,
                () => SotorServantRoads.LastTeach == SotorServantRoads.TeachOutcome.None, null, null, P - 1);
            Ask(s, "q_teach_other", Teach, G + "_teach_other_a", "sotor_servant_p_teach_other", null, 102);

            Say(s, "teach_other_a", G + "_teach_other_a", Beast, "sotor_servant_a_teach_cage", S);
            Opt(s, "teach_beast", Beast, G + "_teach_beast_a", "sotor_servant_p_teach_beast", null, null, 101);
            Land(s, "teach_beast_a", G + "_teach_beast_a", Teach, "sotor_servant_a_teach_beast", S, null,
                () => SotorCaliban.MarkTold("the servant's \"The one in the cage.\""));
            Opt(s, "beast_back", Beast, Beast + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "beast_back_npc", Beast + "_back_npc", Teach, "sotor_servant_back", S);
            Opt(s, "teach_back", Teach, Teach + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "teach_back_npc", Teach + "_back_npc", Can, "sotor_servant_back", S);
        }

        private static bool PiecesInYours => SotorServantRoads.Cache == 2;

        private static bool Briefing() => ServantTalk() && SotorServantInterlude.AskDue && Begin() && SotorServantFlame.SetNames();

        private static void Briefed()
        {
            SotorServantInterlude.OnAsked();
            OpenerUsed();
        }

        private static void AddInterlude(CampaignGameStarter s)
        {

            s.AddDialogLine(G + "_flame_plea", "start", Close, SotorText.Get("sotor_servant_flame_plea"),
                () =>
                {
                    Hero her = SotorServantFlame.Find();
                    return her != null && her.IsAlive && her.IsPrisoner && Hero.OneToOneConversationHero == her;
                }, null, P + 400);

            Say(s, "il_killed_court", "start", G + "_il_adj", "sotor_servant_killed_raised", S,
                () => ServantTalk() && SotorServantInterlude.KilledLineDue && SotorServantTrialCourt.InSession && Begin(),
                () => { SotorServantInterlude.KilledLineSaid(); OpenerUsed(); }, P + 56);
            Say(s, "il_killed_adj", G + "_il_adj", Close, "sotor_servant_court_adjourned", M, () => SotorServantTrialCourt.JoinMort(),
                SotorServantTrialCourt.AdjournedSaid);

            Say(s, "il_killed", "start", Close, "sotor_servant_killed_raised", S,
                () => ServantTalk() && SotorServantInterlude.KilledLineDue && Begin(),
                () => { SotorServantInterlude.KilledLineSaid(); OpenerUsed(); }, P + 55);

            Say(s, "il_spared", "start", IlAsk, "sotor_servant_spared", S,
                () => ServantTalk() && SotorServantInterlude.SparedLineDue && !SotorServantInterlude.FetchingOpen && Begin() && SotorServantFlame.SetNames(),
                () => { SotorServantInterlude.SparedLineDue = false; OpenerUsed(); }, P + 54);
            Say(s, "il_spared_hub", "start", Hub, "sotor_servant_spared", S,
                () => ServantTalk() && SotorServantInterlude.SparedLineDue && SotorServantInterlude.FetchingOpen && Begin(),
                () => { SotorServantInterlude.SparedLineDue = false; OpenerUsed(); }, P + 54);

            Run(s, "il_brief_m", "start", IlAsk, () => PiecesInYours && SotorServantSanctum.LichNear && Briefing() && Join(M), Briefed, P + 45,
                (S, You, "sotor_servant_ask"), (S, You, "sotor_servant_brief_vessel"), (S, You, "sotor_servant_brief_marble"),
                (M, S, "sotor_servant_gem_mort"), (S, You, "sotor_servant_brief_oath"), (S, You, "sotor_servant_brief_claribel"));
            Run(s, "il_brief_p", "start", IlAsk, () => PiecesInYours && !SotorServantSanctum.LichNear && Briefing(), Briefed, P + 45,
                (S, You, "sotor_servant_ask"), (S, You, "sotor_servant_brief_vessel"), (S, You, "sotor_servant_brief_marble"),
                (S, You, "sotor_servant_brief_oath"), (S, You, "sotor_servant_brief_claribel"));
            Run(s, "il_brief", "start", IlAsk, () => !PiecesInYours && Briefing(), Briefed, P + 45,
                (S, You, "sotor_servant_ask"), (S, You, "sotor_servant_brief_vessel"), (S, You, "sotor_servant_brief_look"),
                (S, You, "sotor_servant_brief_oath"), (S, You, "sotor_servant_brief_claribel"));

            Say(s, "il_brief_again", "start", IlAsk, "sotor_servant_brief_again", S,
                () => ServantTalk() && SotorServantInterlude.BriefAgainDue && OpenerFree && Begin() && SotorServantFlame.SetNames(), OpenerUsed, P + 44);

            Opt(s, "p_hub_favor", Hub, G + "_hub_favor_a", "sotor_servant_p_favor",
                () => SotorServantInterlude.BriefAgainDue && SotorServantFlame.SetNames(), null, 104);
            Say(s, "hub_favor_a", G + "_hub_favor_a", IlAsk, "sotor_servant_brief_again", S);
            Say(s, "il_again", "start", Hub, "sotor_servant_ask_again", S,
                () => ServantTalk() && SotorServantInterlude.FetchingOpen && OpenerFree && Begin(), OpenerUsed, P + 44);

            for (int i = 0; i < SotorServantFlame.MovedLines; i++)
            {
                int n = i;
                Say(s, "il_moved_" + (n + 1), "start", Hub, "sotor_servant_flame_moved_" + (n + 1), S,
                    () => ServantTalk() && SotorServantFlame.MovedDue && SotorServantFlame.MovedLine == n && Begin() && SotorServantFlame.SetNames(),
                    () => { SotorServantFlame.MovedSaid(); OpenerUsed(); }, P + 46);
            }

            Say(s, "il_escaped", "start", Hub, "sotor_servant_flame_escaped", S,
                () => ServantTalk() && SotorServantFlame.EscapedDue && Begin() && SotorServantFlame.SetNames(),
                () => { SotorServantFlame.EscapedSaid(); OpenerUsed(); }, P + 47);

            Opt(s, "il_p_qs", IlAsk, G + "_il_qs_a", "sotor_servant_p_questions", null, null, 105);
            Say(s, "il_qs_a", G + "_il_qs_a", IlQs, "sotor_servant_a_questions", S);
            KeepOpen(IlQs, "il_p_kill", null);
            Opt(s, "il_qs_back", IlQs, IlQs + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Say(s, "il_qs_back_npc", IlQs + "_back_npc", IlAsk, "sotor_servant_back", S);

            Ask(s, "il_p_why", IlQs, G + "_il_why_a", "sotor_servant_p_brief_why", null, 105);
            Say(s, "il_why_a", G + "_il_why_a", IlWhy, "sotor_servant_brief_why", S);
            Ask(s, "il_p_go", IlWhy, G + "_il_go_a", "sotor_servant_p_brief_go", null, 103);
            Land(s, "il_go_a", G + "_il_go_a", IlWhy, "sotor_servant_brief_go", S);
            Ask(s, "il_p_take", IlWhy, G + "_il_take_a", "sotor_servant_p_brief_take", () => SotorServantFlame.SetNames(), 102);
            Say(s, "il_take_a", G + "_il_take_a", G + "_il_take_b", "sotor_servant_brief_take", S, () => SotorServantFlame.SetNames());
            Land(s, "il_take_b", G + "_il_take_b", IlWhy, "sotor_servant_brief_take_2", S);
            Opt(s, "il_why_back", IlWhy, IlWhy + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "il_why_back_npc", IlWhy + "_back_npc", IlQs, "sotor_servant_back", S);

            Ask(s, "il_p_what", IlQs, G + "_il_what_a", "sotor_servant_p_brief_what", null, 104);

            Land(s, "il_what_a", G + "_il_what_a", IlWhat, "sotor_servant_brief_what", S);
            Ask(s, "il_p_owe", IlWhat, G + "_il_owe_a", "sotor_servant_p_brief_owe", () => !PiecesInYours, 103);
            Land(s, "il_owe_a", G + "_il_owe_a", IlWhat, "sotor_servant_brief_owe", S);
            Opt(s, "il_what_back", IlWhat, IlWhat + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Land(s, "il_what_back_npc", IlWhat + "_back_npc", IlQs, "sotor_servant_back", S);

            Opt(s, "il_p_yes", IlAsk, G + "_il_yes_a", "sotor_servant_p_ask_yes", null, null, 103);
            Say(s, "il_yes_a", G + "_il_yes_a", Close, "sotor_servant_ask_yes", S, null, SotorServantInterlude.GetHer);

            Opt(s, "il_p_kill", IlQs, G + "_il_kill_a", "sotor_servant_p_ask_kill", null, null, 102);
            Run(s, "il_bargain", G + "_il_kill_a", IlKill, null, null, P,
                (S, You, "sotor_servant_ask_kill"), (S, You, "sotor_servant_ask_kill_2"));
            Opt(s, "il_p_fair", IlKill, G + "_il_fair_a", "sotor_servant_p_kill_fair", null, null, 103);
            Say(s, "il_fair_a", G + "_il_fair_a", IlAsk, "sotor_servant_kill_fair", S, () => !SotorServantInterlude.FetchingOpen, null, P + 1);
            Say(s, "il_fair_hub", G + "_il_fair_a", Hub, "sotor_servant_kill_fair", S);
            Opt(s, "il_p_still", IlKill, G + "_il_still_a", "sotor_servant_p_kill_still", null, null, 102);
            Say(s, "il_still_a", G + "_il_still_a", Close, "sotor_servant_kill_still", S, null, SotorServantInterlude.AskKill);
            Opt(s, "il_kill_back", IlKill, IlKill + "_back_npc", "sotor_servant_p_back", null, null, 90);
            Say(s, "il_kill_back_npc", IlKill + "_back_npc", IlQs, "sotor_servant_back", S, () => !SotorServantInterlude.FetchingOpen, null, P + 1);
            Say(s, "il_kill_back_hub", IlKill + "_back_npc", Hub, "sotor_servant_back", S);

            Opt(s, "il_p_no", IlAsk, G + "_il_no_a", "sotor_servant_p_ask_no", null, null, 99);
            Say(s, "il_no_a", G + "_il_no_a", Close, "sotor_servant_ask_no", S, null, SotorServantInterlude.NotNow);
        }

        private const int MortTitle = 340;

        private static void AddTitle(CampaignGameStarter s)
        {
            var lines = new (Func<Agent> who, Func<Agent> to, string text)[]
            {
                (S, M, "sotor_servant_title_ask"), (M, S, "sotor_servant_title_decline"),
            };
            Run(s, "title", "start", Close, () => ServantTalk() && SotorServantCompanion.TitleDue && M() != null && Begin() && Join(M),
                SotorServantCompanion.TitleSaid, P + 40, lines);
            Run(s, "title_m", "start", Close, () => LichTalk() && SotorServantCompanion.TitleDue && S() != null && Begin() && Join(S),
                SotorServantCompanion.TitleSaid, MortTitle, lines);
        }

        private static bool AdviceOffered() => Risen || (Accepted && B.Stage >= SotorMythicPathBehavior.LichTomes);

        private static void CageShout()
        {
            try { MBInformationManager.AddQuickInformation(SotorText.GetObject("sotor_servant_a_name_cage"), 3000, null, null, ""); }
            catch { }
        }

        private static bool ServantKnown() => SotorServant.AtHisBroom && SotorServant.Yielded && SotorServant.Met;

        private static bool SweeperAsk() => ServantKnown() && !SotorServantCompanion.Bound;

        private static bool OthersKnown() => LichTalk() && (ServantKnown() || SotorServant.CalibanInSanctum || SotorServantCompanion.Bound);

        private static bool CageUnnamed() => SotorServant.CalibanInSanctum && !SotorServant.CalibanNamed;

        private static bool CageNamed() => SotorServant.CalibanInSanctum && SotorServant.CalibanNamed;

        private static int MortTeachTurn => Math.Abs(SotorCaliban.Get(SotorCaliban.KMortTeach)) % 3;

        private static void NextMortTeach() => SotorCaliban.Set(SotorCaliban.KMortTeach, SotorCaliban.Get(SotorCaliban.KMortTeach) + 1);

        private static void AddMort(CampaignGameStarter s)
        {

            Say(s, "m_changed", "start", LichRisen, "sotor_servant_m_changed", null,
                () => LichTalk() && Risen && ServantChanged && Rec(KMortChanged) == 0 && Begin(),
                () => SotorServant.Set(KMortChanged, 1), MortChanged);
            Opt(s, "mo_w", LichSq, G + "_mo_w_a", "sotor_caliban_m_p_others", OthersKnown, () => _asked.Clear(), 99);
            Say(s, "mo_w_a", G + "_mo_w_a", MoW, "sotor_caliban_m_others", M);
            Ask(s, "mo_w_sweeper", MoW, G + "_mo_w_sw", "sotor_servant_m_p_sweeper", SweeperAsk, 103);
            Land(s, "mo_w_sw", G + "_mo_w_sw", MoW, "sotor_servant_m_sweeper", M);
            Ask(s, "mo_w_cage", MoW, G + "_mo_w_cage_a", "sotor_caliban_m_p_cage", CageUnnamed, 102);
            Say(s, "mo_w_cage_a", G + "_mo_w_cage_a", MoW, "sotor_caliban_m_name", M, null, () => SotorCaliban.Name("Mort's naming, stage 4-5"));
            Ask(s, "mo_w_cal", MoW, G + "_mo_w_cal_a", "sotor_caliban_m_p_caliban", CageNamed, 102);
            Say(s, "mo_w_cal_a", G + "_mo_w_cal_a", MoWC, "sotor_caliban_m_caliban", M);
            Ask(s, "mo_w_danger", MoWC, G + "_mo_w_danger_a", "sotor_caliban_m_p_danger", null, 103);
            Land(s, "mo_w_danger_a", G + "_mo_w_danger_a", MoWC, "sotor_caliban_m_caliban_danger", M);
            Ask(s, "mo_w_teach", MoWC, G + "_mo_w_teach_a", "sotor_caliban_m_p_teaching", () => SotorCaliban.LessonsTaken > 0, 102);

            Land(s, "mo_w_lazy", G + "_mo_w_teach_a", MoWC, "sotor_caliban_m_lazy", M, () => MortTeachTurn == 0, NextMortTeach);
            Land(s, "mo_w_short", G + "_mo_w_teach_a", MoWC, "sotor_caliban_m_shortcuts", M, () => MortTeachTurn == 1, NextMortTeach);
            Land(s, "mo_w_prosp", G + "_mo_w_teach_a", MoWC, "sotor_caliban_m_prospero", M, () => MortTeachTurn == 2, NextMortTeach);
            Opt(s, "mo_wc_back", MoWC, G + "_mo_wc_back_npc", "sotor_myth_lich_p_teach_back", null, null, 90);
            Land(s, "mo_wc_back_npc", G + "_mo_wc_back_npc", MoW, "sotor_myth_lich_q6_what_else", M);
            Opt(s, "mo_w_back", MoW, G + "_mo_w_back_npc", "sotor_myth_lich_p_teach_back", null, null, 90);
            Land(s, "mo_w_back_npc", G + "_mo_w_back_npc", LichSq, "sotor_myth_lich_q6_what_else", M);

            Opt(s, "mo_r", LichOthers, G + "_mo_r_a", "sotor_caliban_m_p_others", OthersKnown, () => _asked.Clear(), 105);
            Say(s, "mo_r_a", G + "_mo_r_a", MoR, "sotor_caliban_m_others", M);

            Ask(s, "mo_r_barrow", MoR, G + "_mo_r_brw", "sotor_myth_lich_p_barrow", SotorLichDialogs.AscensionOver, 101, MortTip);
            Land(s, "mo_r_brw_hand", G + "_mo_r_brw", MoR, "sotor_servant_barrow_mort", M, () => _mortTip == MortTipHanded);
            Land(s, "mo_r_brw_new", G + "_mo_r_brw", MoR, "sotor_myth_lich_barrow_new", M, () => _mortTip == SotorLichBarrowTips.Answer.New);
            Land(s, "mo_r_brw_standing", G + "_mo_r_brw", MoR, "sotor_myth_lich_barrow_standing", M, () => _mortTip == SotorLichBarrowTips.Answer.Standing);
            Land(s, "mo_r_brw_none", G + "_mo_r_brw", MoR, "sotor_myth_lich_barrow_none", M, () => _mortTip == SotorLichBarrowTips.Answer.None);
            Ask(s, "mo_r_sweeper", MoR, G + "_mo_r_sw", "sotor_servant_m_p_sweeper", SweeperAsk, 103);
            Land(s, "mo_r_sw", G + "_mo_r_sw", MoR, "sotor_servant_m_sweeper_risen", M);
            Ask(s, "mo_r_sweeper_lich", MoR, G + "_mo_r_swl", "sotor_servant_m_p_sweeper", () => SotorServantCompanion.Bound, 103);
            Land(s, "mo_r_swl", G + "_mo_r_swl", MoR, "sotor_servant_m_sweeper_lich", M);
            Ask(s, "mo_r_cage", MoR, G + "_mo_r_cage_a", "sotor_caliban_m_p_cage", CageUnnamed, 102);
            Say(s, "mo_r_cage_a", G + "_mo_r_cage_a", MoR, "sotor_caliban_m_name", M, null, () => SotorCaliban.Name("Mort's naming, risen"));
            Ask(s, "mo_r_cal", MoR, G + "_mo_r_cal_a", "sotor_caliban_m_p_caliban", CageNamed, 102);
            Say(s, "mo_r_cal_a", G + "_mo_r_cal_a", MoRC, "sotor_caliban_m_caliban", M);
            Ask(s, "mo_r_danger", MoRC, G + "_mo_r_danger_a", "sotor_caliban_m_p_danger", null, 103);
            Land(s, "mo_r_danger_a", G + "_mo_r_danger_a", MoRC, "sotor_caliban_m_caliban_danger", M);
            Ask(s, "mo_r_teach", MoRC, G + "_mo_r_teach_a", "sotor_caliban_m_p_teaching", () => SotorCaliban.LessonsTaken > 0, 102);
            Land(s, "mo_r_lazy", G + "_mo_r_teach_a", MoRC, "sotor_caliban_m_lazy", M, () => MortTeachTurn == 0, NextMortTeach);
            Land(s, "mo_r_short", G + "_mo_r_teach_a", MoRC, "sotor_caliban_m_shortcuts", M, () => MortTeachTurn == 1, NextMortTeach);
            Land(s, "mo_r_prosp", G + "_mo_r_teach_a", MoRC, "sotor_caliban_m_prospero", M, () => MortTeachTurn == 2, NextMortTeach);
            Opt(s, "mo_rc_back", MoRC, G + "_mo_rc_back_npc", "sotor_myth_lich_p_teach_back", null, null, 90);
            Land(s, "mo_rc_back_npc", G + "_mo_rc_back_npc", MoR, "sotor_myth_lich_q6_what_else", M);
            Opt(s, "mo_r_back", MoR, G + "_mo_r_back_npc", "sotor_myth_lich_p_teach_back", null, null, 90);
            Land(s, "mo_r_back_npc", G + "_mo_r_back_npc", LichOthers, "sotor_myth_lich_q6_what_else", M);
        }

        public static bool MortHouseholdOpen() => OthersKnown();

        private const SotorLichBarrowTips.Answer MortTipHanded = (SotorLichBarrowTips.Answer)(-1);
        private static SotorLichBarrowTips.Answer _mortTip;

        private static void MortTip()
        {
            if (ServantKnown())
            {
                _mortTip = MortTipHanded;
                return;
            }
            _mortTip = SotorLichBarrowTips.Ask(out TaleWorlds.CampaignSystem.Settlements.Settlement near);
            try { MBTextManager.SetTextVariable("SETTLEMENT", near?.Name ?? new TextObject("")); } catch { }
        }
    }
}
