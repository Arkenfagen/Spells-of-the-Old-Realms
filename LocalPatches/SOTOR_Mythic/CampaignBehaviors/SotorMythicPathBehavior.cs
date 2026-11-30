using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using SOTOR.Quests;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    public enum SotorPath { None = 0, Lich = 1, Vampire = 2 }

    public enum SotorPathStep { None = 0, Called = 1, Accepted = 2, Risen = 3 }

    public class SotorMythicPathBehavior : CampaignBehaviorBase
    {

        public const int LichSouls = 1;
        public const int LichLords = 2;
        public const int LichSanctum = 3;
        public const int LichTomes = 4;
        public const int LichPhylactery = 5;
        public const int LichSpouse = 6;
        public const int LichAscension = 7;

        public const int StageScheme = 2;

        public const int BloodFeed = 1;
        public const int BloodHunt = 2;
        public const int BloodLair = 3;
        public const int BloodThralls = 4;
        public const int BloodRoyal = 5;
        public const int BloodDuel = 6;
        public const int BloodCoffin = 7;

        public const int SoulsTarget = 100;
        public const int LordsTarget = 5;
        public const int SpellsTarget = 20;
        public const int EnchantsTarget = 20;

        public const int TomeScrollsTarget = 50;
        public const int FeedTarget = 100;
        public const int HuntTarget = 1000;
        public const int StealthKillWorth = 10;
        public const int ThrallsTarget = 5;

        public const string KSouls = "souls";
        public const string KLords = "lords";
        public const string KFed = "fed";
        public const string KHunt = "hunt";
        public const string KThralls = "thralls";
        public const string KLichClosed = "lich_closed";
        public const string KBloodClosed = "blood_closed";
        public const string KSpouseGiven = "spouse_given";

        public const string KSpouseFemale = "spouse_female";

        public const string KSpouseNoWedding = "spouse_no_wedding";
        public const string KRoyalTurned = "royal_turned";
        public const string KDuelWon = "duel_won";
        public const string KReported = "reported";

        public const string KIntroOwed = "intro_owed";
        public const string KHello = "hello";
        public const string KFirstHeld = "first_held";
        public const string KFirstBack = "first_back";
        public const string KAwake = "awake";
        public const string KRegaliaGiven = "regalia_given";
        public const string KAskedWho = "asked_who";
        public const string KAskedWhy = "asked_why";
        public const string KAskedWhy2 = "asked_why_sanctum";
        public const string KShamshirWon = "shamshir_won";
        public const string KTablutKnown = "tablut_known";
        public const string KVisitorUntil = "visitor_until";
        public const string KVisitorDue = "visitor_due";
        public const string KAskedFriend = "asked_friend";
        public const string KLichDied = "lich_died";
        public const string KLichDeaths = "lich_deaths";
        public const string KChamberAt = "chamber_at";
        public const string KPhylStep = "phyl_step";

        public const string KBloodKeep = "blood_keep";
        public const string KPhylAt = "phyl_at";
        public const string KTomeScrolls = "tome_scrolls";
        public const string KTeachAsked = "teach_asked";
        public const string KVisitorMet = "visitor_met";
        public const string KElderSlain = "elder_slain";
        public const string KGravemootDone = "gravemoot_done";

        public const string KGmHeardMortVash = "gm_heard_mort_vash";
        public const string KGmRocksOffered = "gm_rocks_offered";
        public const string KGmHumbledVash = "gm_humbled_vash";

        private string _owner = "";
        private int _path;
        private int _step;
        private int _stage;
        private Dictionary<string, int> _n = new Dictionary<string, int>();
        private string _sanctum = "";
        private string _lair = "";
        private string _royalSpouse = "";
        private List<string> _thralls = new List<string>();

        private string _questBarrow = "";

        private string _royalKingdom = "";

        private string _firstLord = "";
        private int _scheme = StageScheme;

        public static SotorMythicPathBehavior Current => Campaign.Current?.GetCampaignBehavior<SotorMythicPathBehavior>();

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, OnHourlyTick);
            CampaignEvents.WeeklyTickEvent.AddNonSerializedListener(this, SotorMythicRewards.GatherSanctumDead);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, SotorMythicRewards.TrainSanctumDead);
            CampaignEvents.CanHeroDieEvent.AddNonSerializedListener(this, CanHeroDie);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, EnsureABarrow);

            CampaignEvents.TickEvent.AddNonSerializedListener(this, SotorLichDeath.OnTick);
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, SotorLichDeath.OnGameMenuOpened);

            CampaignEvents.TickEvent.AddNonSerializedListener(this, dt => SotorMentorDuel.RunPending());

            CampaignEvents.TickEvent.AddNonSerializedListener(this, dt => JoinFirstLordIfDue());
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, args => JoinFirstLordIfDue());

            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, args => SotorMentorDuel.RunPending());
            CampaignEvents.ConversationEnded.AddNonSerializedListener(this, OnConversationEnded);

            CampaignEvents.PlayerInventoryExchangeEvent.AddNonSerializedListener(this, (bought, sold, trading) => RefreshQuest());
            CampaignEvents.OnItemsDiscardedByPlayerEvent.AddNonSerializedListener(this, roster => RefreshQuest());
            CampaignEvents.TickEvent.AddNonSerializedListener(this, WatchVials);

            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, (victim, killer, detail, notify) =>
            {
                if (Path == SotorPath.Vampire && SotorBloodPath.IsTurnedLord(victim)) RefreshQuest();
            });
        }

        private int _lastVials = -1, _vialsLookAt;

        private void WatchVials(float dt)
        {
            if (Path != SotorPath.Vampire || SotorBloodPath.Step != SotorBloodPath.DragonBlood) return;
            int now = Environment.TickCount;
            if (now - _vialsLookAt < 500) return;
            _vialsLookAt = now;
            int vials = SotorPhylactery.CountInPacks(SotorPhylactery.DragonBloodId);
            if (vials == _lastVials) return;
            _lastVials = vials;
            RefreshQuest();
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_mythic_owner", ref _owner);
            dataStore.SyncData("sotor_mythic_path", ref _path);
            dataStore.SyncData("sotor_mythic_step", ref _step);
            dataStore.SyncData("sotor_mythic_stage", ref _stage);
            dataStore.SyncData("sotor_mythic_counters", ref _n);
            dataStore.SyncData("sotor_mythic_sanctum", ref _sanctum);
            dataStore.SyncData("sotor_mythic_lair", ref _lair);
            dataStore.SyncData("sotor_mythic_royal", ref _royalSpouse);
            dataStore.SyncData("sotor_mythic_thralls", ref _thralls);
            dataStore.SyncData("sotor_mythic_qbarrow", ref _questBarrow);
            dataStore.SyncData("sotor_mythic_rkingdom", ref _royalKingdom);
            dataStore.SyncData("sotor_mythic_flord", ref _firstLord);

            int scheme = dataStore.IsLoading ? 1 : _scheme;
            dataStore.SyncData("sotor_mythic_scheme", ref scheme);
            if (dataStore.IsLoading)
            {
                _scheme = scheme;
                Renumber();
            }
            if (_firstLord == null) _firstLord = "";
            if (_owner == null) _owner = "";
            if (_n == null) _n = new Dictionary<string, int>();
            if (_sanctum == null) _sanctum = "";
            if (_lair == null) _lair = "";
            if (_royalSpouse == null) _royalSpouse = "";
            if (_thralls == null) _thralls = new List<string>();
            if (_questBarrow == null) _questBarrow = "";
            if (_royalKingdom == null) _royalKingdom = "";
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            CheckOwner();
            SotorMentorDialogs.AddDialogs(starter);
            SotorMythicTransform.ReapplyRace();
            SotorMythicTransform.RegisterRegalia();
            SotorMentorHeroes.OnSessionLaunched();

            SotorAgelessVampires.Ensure();

            SotorMythicHeirs.Ensure();
            SotorVoiceActingCompat.ApplyPreferences(this);
            CheckDollActionIds();
            SotorLog.Info($"Mythic paths: {Describe()}.");
        }

        private void OnHourlyTick()
        {
            CheckOwner();
            RefreshQuest();
        }

        private static void CheckDollActionIds()
        {
            try
            {
                int cached = TaleWorlds.MountAndBlade.ActionIndexCache.act_inventory_idle_start.Index;
                int live = TaleWorlds.MountAndBlade.MBAnimation.GetActionCodeWithName("act_inventory_idle_start");
                if (cached == live) SotorLog.Info($"Doll action ids: fine (act_inventory_idle_start = {live}).");
                else SotorLog.Warn($"Doll action ids: read too early (act_inventory_idle_start kept {cached}, the game's is {live}); "
                                   + "the inventory doll lies flat. A Harmony patch at load on a class with static action ids does this.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Doll action ids: could not be checked ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Renumber()
        {
            if (_scheme >= StageScheme) return;
            int was = _stage;
            if (Path == SotorPath.Lich && Step == SotorPathStep.Accepted)
            {
                switch (_stage)
                {
                    case 3: _stage = string.IsNullOrEmpty(_sanctum) ? LichSanctum : LichTomes; break;
                    case 4: _stage = LichSanctum; break;
                    case 6:
                    case 7: _stage = LichSpouse; break;
                    case 8: _stage = LichAscension; break;
                }

                SetFlag(KHello, true);
            }
            _scheme = StageScheme;
            SotorLog.Info($"Mythic paths: an old record renumbered to the seven stages (stage {was} -> {_stage}).");
        }

        public bool LichAtGraveyard => Path == SotorPath.Lich
            && (Step == SotorPathStep.Called || (Step == SotorPathStep.Accepted && _stage <= LichSanctum));

        public bool LichInSanctum => Path == SotorPath.Lich
            && (Step == SotorPathStep.Risen || (Step == SotorPathStep.Accepted && _stage >= LichTomes && _stage <= LichPhylactery));

        public bool LichInChamber => Path == SotorPath.Lich
            && (Step == SotorPathStep.Risen || (Step == SotorPathStep.Accepted && _stage >= LichSpouse));

        public const int PhylChapter = 1, PhylCram = 2, PhylShown = 3, PhylGather = 4;

        public int PhylStep
        {
            get
            {
                int step = Get(KPhylStep);
                if (step != 0) return step;
                return Get(KIntroOwed) == LichPhylactery ? PhylChapter : PhylGather;
            }
        }

        public void SetPhylStep(int step, int waitHours = 0)
        {
            SetValue(KPhylStep, step);
            if (waitHours > 0) SetValue(KPhylAt, (int)CampaignTime.Now.ToHours + waitHours);
            SotorLog.Info($"Mythic paths: the phylactery's beat {step}{(waitHours > 0 ? $", for {waitHours} hours" : "")}.");
            RefreshQuest();
        }

        private bool AtPhylactery => Path == SotorPath.Lich && Step == SotorPathStep.Accepted && _stage == LichPhylactery;
        private bool PhylDayOver => CampaignTime.Now.ToHours >= Get(KPhylAt);
        public bool PhylReading => AtPhylactery && PhylStep == PhylChapter && !PhylDayOver;
        public bool PhylExtensionDue => AtPhylactery && PhylStep == PhylChapter && PhylDayOver;
        public bool PhylCramming => AtPhylactery && PhylStep == PhylCram && !PhylDayOver;
        public bool PhylRevealDue => AtPhylactery && PhylStep == PhylCram && PhylDayOver;
        public bool PhylListDue => AtPhylactery && PhylStep == PhylShown;
        public bool PhylGathering => AtPhylactery && PhylStep == PhylGather;

        public bool PhylacteryFinished => CampaignTime.Now.ToHours >= Get(KChamberAt);

        public bool ChamberOpen => Path == SotorPath.Lich
            && (Step == SotorPathStep.Risen
                || (Step == SotorPathStep.Accepted && ((_stage == LichPhylactery && (PhylRevealDue || PhylStep >= PhylShown))
                    || (_stage >= LichSpouse && PhylacteryFinished))));

        public bool LichHereInSanctum => Path == SotorPath.Lich
            && (Step == SotorPathStep.Risen
                || (Step == SotorPathStep.Accepted && (_stage == LichTomes || (_stage == LichPhylactery && !PhylCramming)
                    || (_stage >= LichSpouse && PhylacteryFinished))));

        public bool LichInRitualRoom => Path == SotorPath.Lich
            && ((Step == SotorPathStep.Risen && Get(KAwake) == 0)
                || (Step == SotorPathStep.Accepted && ((_stage == LichPhylactery && (PhylRevealDue || PhylListDue))
                    || (_stage >= LichSpouse && PhylacteryFinished))));

        public bool LichStandsWithoutBook => PhylExtensionDue;

        public Hero FirstLord => string.IsNullOrEmpty(_firstLord) ? null : Hero.FindFirst(h => h.StringId == _firstLord);

        public void NoteFirstLord(Hero lord)
        {
            _firstLord = lord?.StringId ?? "";
            SetFlag(KHello, false);
            SetFlag(KFirstHeld, lord != null);
            SetFlag(KFirstBack, false);
        }

        public bool FirstLordIsHeld
        {
            get
            {
                Hero lord = FirstLord;
                if (lord == null) return false;
                if (lord.HeroState == Hero.CharacterStates.Disabled) return true;
                return lord.IsDead && Get(KFirstHeld) > 0;
            }
        }

        public bool FirstLordBackBeforeSignOff
        {
            get
            {
                if (Path != SotorPath.Lich || Step != SotorPathStep.Accepted || _stage != LichSouls || Get(KFirstBack) <= 0) return false;
                Hero lord = FirstLord;
                return lord != null && lord.IsAlive;
            }
        }

        public const string KFirstJoin = "first_join";
        public const string KFirstRisen = "first_risen";

        public bool ShowFirstLordAtGraveyard
            => FirstLordDueBack || (Path == SotorPath.Lich && Step == SotorPathStep.Accepted && _stage == LichLords && FirstLordIsHeld)
               || FirstLordBackBeforeSignOff || AwaitingHello;

        public void FirstLordRisesAtGraveyard()
        {
            try
            {
                if (!ShowFirstLordAtGraveyard || !FirstLordIsHeld) return;
                Hero lord = FirstLord;
                if (lord == null) return;
                if (lord.IsDead)
                {
                    if (SotorUndeadLordsBehavior.Current != null && SotorUndeadLordsBehavior.Current.RiseHeld(lord))
                    {
                        SetFlag(KFirstHeld, false);
                        SetFlag(KFirstRisen, true);
                    }
                    return;
                }
                int race = SotorUndeadLordsBehavior.RaceIndex();
                SotorUndeadLordsBehavior.GiveUndeadBody(lord, race);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: the first lord's rising at the graveyard failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public void FirstLordToJoin()
        {
            if (!FirstLordIsHeld) return;
            SetFlag(KFirstJoin, true);
            SotorLog.Info("Mythic paths: the first lord joins you once you leave the graveyard.");
        }

        private void JoinFirstLordIfDue()
        {
            try
            {
                if (Get(KFirstJoin) <= 0 || TaleWorlds.MountAndBlade.Mission.Current != null) return;
                SetFlag(KFirstJoin, false);
                Hero lord = FirstLord;

                bool back = lord != null && FirstLordIsHeld && SotorUndeadLordsBehavior.Current != null
                            && SotorUndeadLordsBehavior.Current.Reveal(lord, remember: Get(KFirstRisen) <= 0);
                if (back)
                {
                    SetFlag(KFirstHeld, false);
                    SetFlag(KFirstRisen, false);
                }
                SotorLog.Info($"Mythic paths: the first lord {lord?.Name} ({lord?.StringId}) {(back ? "joins you, back from the grave" : "could not join you")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: the first lord's joining failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public bool AwaitingHello
        {
            get
            {
                if (Path != SotorPath.Lich || Step != SotorPathStep.Accepted || _stage != LichLords || Get(KHello) > 0) return false;
                Hero lord = FirstLord;
                return lord != null && ((lord.IsAlive && lord.HeroState == Hero.CharacterStates.Active) || FirstLordIsHeld);
            }
        }

        public bool FirstLordDueBack
        {
            get
            {
                if (Path != SotorPath.Lich || Step != SotorPathStep.Accepted || _stage != LichSouls || !StageTaskDone()) return false;
                return FirstLordIsHeld;
            }
        }

        public void BringBackFirstLord()
        {
            Hero lord = FirstLord;
            if (lord != null && lord.IsAlive && Get(KFirstBack) > 0)
            {
                SetFlag(KFirstBack, false);
                SetFlag(KHello, false);
                return;
            }
            SetFlag(KHello, lord == null || !FirstLordIsHeld);
            SotorLog.Info($"Mythic paths: the first lord {lord?.Name} ({lord?.StringId}) {(FirstLordIsHeld ? "waits to be greeted, still held" : "is not held; no greeting")}.");
        }

        private void OnConversationEnded(IEnumerable<CharacterObject> characters)
        {
            try
            {
                if (!AwaitingHello || characters == null) return;
                Hero lord = FirstLord;
                foreach (var c in characters)
                {
                    if (c?.HeroObject != null && c.HeroObject == lord)
                    {
                        SetFlag(KHello, true);
                        SotorLog.Info($"Mythic paths: the first lord {lord.Name} has been greeted.");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: the hello check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void EnsureABarrow() => EnsureABarrow(true);

        public string QuestBarrowId => _questBarrow;

        public void EnsureServantBarrow(bool retrack)
        {
            EnsureABarrow(false);
            if (!retrack) return;
            var his = SotorServant.HisBarrow();
            if (his != null) SotorMythicQuest.Active(SotorPath.Lich)?.TrackOnlyHideout(his);
        }

        private void EnsureABarrow(bool announce)
        {
            try
            {
                if (Path != SotorPath.Lich || Step != SotorPathStep.Accepted || _stage != LichSanctum || !string.IsNullOrEmpty(_sanctum)) return;

                if (SotorServant.HisBarrow() != null) return;
                if (NoHideoutsOnTheMap()) return;
                if (!SotorRestlessCryptBehavior.CanMakeBarrows) return;

                TaleWorlds.CampaignSystem.Settlements.Settlement made = SotorRestlessCryptBehavior.ExistingQuestBarrow();
                string result = made != null ? $"adopted the quest barrow at {made.StringId}" : null;
                string at = null;
                if (made == null)
                {

                    at = string.IsNullOrEmpty(_questBarrow) || Get("qbarrow_fails") >= 3 ? null : _questBarrow;
                    made = SotorRestlessCryptBehavior.MakeQuestBarrow(at, out result);
                }
                SotorLog.Info($"Mythic paths: the Servant Necromancer's barrow for stage 3{(at != null ? " at " + at : "")}: {result}");
                if (made == null)
                {
                    if (at != null) Add("qbarrow_fails", 1);
                    return;
                }
                _questBarrow = made.StringId;
                SetFlag("qbarrow_fails", false);
                SotorServant.PrepareBarrow(made);
                SotorMythicQuest.Active(SotorPath.Lich)?.TrackOnlyHideout(made);
                if (!announce) return;
                var line = SotorText.GetObject("sotor_myth_barrow_made");
                line.SetTextVariable("NAME", made.Name);
                InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: making a barrow for stage 3 failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _noHideoutsSaid;

        private bool NoHideoutsOnTheMap()
        {
            var all = TaleWorlds.CampaignSystem.Settlements.Hideout.All;
            if (all != null && all.Count > 0) return false;
            SotorLog.Warn("Mythic paths: this map has no hideouts, so stage 4 has no barrow and cannot go on.");
            if (_noHideoutsSaid) return true;
            _noHideoutsSaid = true;
            SotorMentorDuel.Popup("sotor_myth_no_hideouts_title", "sotor_myth_no_hideouts");
            return true;
        }

        private void CanHeroDie(Hero hero, KillCharacterAction.KillCharacterActionDetail cause, ref bool result)
        {
            if (!result || hero == null) return;

            SotorMentorHeroes.CanHeroDie(hero, cause, ref result);
            if (!result) return;

            if (AbilitySystem.Missions.SotorPrisonBreak.Shielded(hero))
            {
                result = false;
                return;
            }

            if (hero == Hero.MainHero
                && (cause == KillCharacterAction.KillCharacterActionDetail.DiedInBattle || cause == KillCharacterAction.KillCharacterActionDetail.WoundedInBattle)
                && AbilitySystem.Missions.SotorGravemootSiegeTest.InGravemoot(TaleWorlds.MountAndBlade.Mission.Current))
            {
                result = false;
                return;
            }

            if (cause == KillCharacterAction.KillCharacterActionDetail.DiedOfOldAge
                && (IsLich(hero) || IsVampire(hero) || IsThrall(hero) || SotorMythicGifts.IsUndeadHero(hero)
                    || SotorMentorHeroes.KeepsHisAge(hero?.StringId)))
            {
                result = false;
                return;
            }
            if ((cause == KillCharacterAction.KillCharacterActionDetail.DiedInBattle || cause == KillCharacterAction.KillCharacterActionDetail.WoundedInBattle)
                && IsLich(hero))
            {
                result = false;
                SotorLog.Info($"Mythic paths: the lich does not die ({cause}).");
            }
        }

        public SotorPath Path => (SotorPath)_path;
        public SotorPathStep Step => (SotorPathStep)_step;
        public int Stage => _stage;
        public string SanctumId => _sanctum;
        public string LairId => _lair;
        public IReadOnlyList<string> Thralls => _thralls;
        public bool LichClosed => Get(KLichClosed) > 0;
        public bool BloodClosed => Get(KBloodClosed) > 0;

        public static bool BloodKeepTaken => Current?.Get(KBloodKeep) > 0;

        public int Get(string key) => _n.TryGetValue(key, out int v) ? v : 0;

        public void Add(string key, int amount)
        {
            if (amount == 0) return;
            _n[key] = Get(key) + amount;
        }

        public void SetFlag(string key, bool on) => _n[key] = on ? 1 : 0;

        public void SetValue(string key, int value) => _n[key] = value;

        public List<KeyValuePair<string, int>> CountersStartingWith(string prefix)
        {
            var found = new List<KeyValuePair<string, int>>();
            foreach (var kv in _n)
            {
                if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) found.Add(kv);
            }
            return found;
        }

        public void RemoveCounter(string key) => _n.Remove(key);

        public string Describe()
        {
            return $"owner={_owner}, path={Path}, step={Step}, stage={_stage}, souls={Get(KSouls)}, lords={Get(KLords)}, fed={Get(KFed)}, "
                   + $"hunt={Get(KHunt)}, thralls={_thralls.Count}, sanctum='{_sanctum}', lair='{_lair}', lichClosed={LichClosed}, bloodClosed={BloodClosed}"

                   + $", bloodStep={Get(SotorBloodPath.KStep)}, spouse={Hero.MainHero?.Spouse?.Name?.ToString() ?? "none"}"
                   + $", exSpouses={Hero.MainHero?.ExSpouses?.Count ?? 0}";
        }

        private void CheckOwner()
        {
            Hero main = Hero.MainHero;
            if (main == null) return;
            if (string.IsNullOrEmpty(_owner))
            {
                _owner = main.StringId;
                return;
            }
            if (_owner == main.StringId) return;

            Hero old = Hero.FindFirst(h => h.StringId == _owner);
            bool retired = old != null && old.IsAlive;
            SotorLog.Info($"Mythic paths: the main hero changed ({_owner} -> {main.StringId}, {(retired ? "retired" : "dead")}); the old road ends. Was: {Describe()}.");
            SotorMythicQuest.Active(SotorPath.Lich)?.EndWithDeath(retired);
            SotorMythicQuest.Active(SotorPath.Vampire)?.EndWithDeath(retired);

            SotorPath walked = Path;
            bool lichClosed = LichClosed || walked == SotorPath.Lich;
            bool bloodClosed = BloodClosed || walked == SotorPath.Vampire;

            if (walked != SotorPath.None)
            {
                try { SotorMythicHeirs.TheDeadLeave("the main hero died"); }
                catch (Exception ex) { SotorLog.Warn($"Mythic paths: the clan's undead could not leave ({ex.GetType().Name}): {ex.Message}"); }
            }
            _owner = main.StringId;
            _path = 0;
            _step = 0;
            _stage = 0;
            _n = new Dictionary<string, int>();
            if (lichClosed) SetFlag(KLichClosed, true);
            if (bloodClosed) SetFlag(KBloodClosed, true);
            SotorMythicMenus.UnnameSanctum(_sanctum);

            try { SotorBloodKeep.B?.Release("the main hero died"); }
            catch (Exception ex) { SotorLog.Warn($"Mythic paths: the Blood Keep could not be released ({ex.GetType().Name}): {ex.Message}"); }
            _sanctum = "";
            _lair = "";
            _royalSpouse = "";
            _firstLord = "";

        }

        private bool IsOwner(Hero hero) => hero != null && hero == Hero.MainHero && hero.StringId == _owner;

        public static bool WalksAPath(Hero hero)
        {
            var b = Current;
            return b != null && b.IsOwner(hero) && b.Path != SotorPath.None;
        }

        public static bool IsLich(Hero hero)
        {
            var b = Current;
            return b != null && b.IsOwner(hero) && b.Path == SotorPath.Lich && b.Step == SotorPathStep.Risen;
        }

        public static bool IsVampire(Hero hero)
        {
            var b = Current;
            return b != null && b.IsOwner(hero) && b.Path == SotorPath.Vampire && b.Step >= SotorPathStep.Accepted;
        }

        public static bool WalksAscension(Hero hero)
        {
            var b = Current;
            return b != null && b.IsOwner(hero) && b.Path == SotorPath.Lich && b.Step >= SotorPathStep.Accepted;
        }

        public static bool HasBlastOfAgony(Hero hero)
        {
            var b = Current;
            if (b == null || !b.IsOwner(hero) || b.Path != SotorPath.Lich) return false;
            return b.Step == SotorPathStep.Risen || (b.Step == SotorPathStep.Accepted && b.Stage > LichSanctum);
        }

        public static bool OnLichPath(Hero hero)
        {
            var b = Current;
            return b != null && b.IsOwner(hero) && b.Path == SotorPath.Lich;
        }

        public static bool OnBloodPath(Hero hero)
        {
            var b = Current;
            return b != null && b.IsOwner(hero) && b.Path == SotorPath.Vampire;
        }

        public static int BloodTier(Hero hero)
        {
            var b = Current;
            if (b == null || !IsVampire(hero)) return 0;
            if (b.Step == SotorPathStep.Risen) return BloodCoffin + 1;

            int step = b.Get(SotorBloodPath.KStep);
            if (step >= SotorBloodPath.Furnished) return 7;
            if (step >= SotorBloodPath.Knighted) return 6;
            if (step >= SotorBloodPath.KeepOurs) return 5;
            if (step >= SotorBloodPath.Rescue) return 4;
            if (step >= SotorBloodPath.FiveRecruited) return 3;
            if (step >= SotorBloodPath.FeastDone) return 2;
            return 1;
        }

        public enum LordAltar { Hidden, First, Raise }

        public LordAltar LordAltarState(Hero main)
        {
            if (main == null || main != Hero.MainHero) return LordAltar.Hidden;
            if (CanRaiseLords(main)) return LordAltar.Raise;
            if (Path == SotorPath.None && !LichClosed) return LordAltar.First;
            return LordAltar.Hidden;
        }

        public bool CanRaiseLords(Hero main)
            => IsOwner(main) && Path == SotorPath.Lich
               && (Step == SotorPathStep.Risen || (Step == SotorPathStep.Accepted && Stage >= LichLords));

        public TextObject FirstLordBlock(Hero main)
        {
            var info = main?.GetExtendedInfo();
            if (info == null || !info.HasLore(SotorLores.LoreOfNecromancy)) return SotorText.GetObject("sotor_myth_need_necro");
            return null;
        }

        public TextObject DrinkBlock(Hero main)
        {
            if (main == null) return SotorText.GetObject("sotor_myth_drink_closed");
            if (Path == SotorPath.Vampire) return SotorText.GetObject("sotor_myth_drink_done");
            if (Path == SotorPath.Lich) return SotorText.GetObject("sotor_myth_drink_lich");
            if (BloodClosed) return SotorText.GetObject("sotor_myth_drink_closed");
            return null;
        }

        public bool CanHoldRites(Hero main) => IsOwner(main) && Path == SotorPath.Lich && Step >= SotorPathStep.Accepted;
        public bool CanFeed(Hero main) => IsOwner(main) && Path == SotorPath.Vampire && Step >= SotorPathStep.Accepted;

        public void OnLordSacrificed(Hero lord, bool raised)
        {
            CheckOwner();
            if (Path == SotorPath.None && !LichClosed)
            {
                _path = (int)SotorPath.Lich;
                _step = (int)SotorPathStep.Called;
                _stage = 0;
                SotorMythicQuest.Begin(SotorPath.Lich);
                ShowCalling("sotor_myth_lich_calling_title", "sotor_myth_lich_calling");
                SotorLog.Info($"Mythic paths: {lord?.Name} was the first lord on the altar; Ascension begins. {Describe()}.");
                return;
            }
            if (Path == SotorPath.Lich && raised) Add(KLords, 1);
            RefreshQuest();
        }

        public void OnPrisonersSacrificed(int killed)
        {
            if (killed <= 0) return;
            CheckOwner();
            if (Path == SotorPath.Vampire) return;
            Add(KSouls, killed);
            RefreshQuest();
        }

        public void OnDrank()
        {
            CheckOwner();
            if (Path != SotorPath.None || BloodClosed) return;
            _path = (int)SotorPath.Vampire;
            _step = (int)SotorPathStep.Called;
            _stage = 0;
            SotorMythicQuest.Begin(SotorPath.Vampire);
            ShowCalling("sotor_myth_blood_calling_title", "sotor_myth_blood_calling");

            try
            {
                InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_myth_blood_contracted"), new Color(0.75f, 0.1f, 0.1f)));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: the Dragon Blood's line failed ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Mythic paths: the Dragon Blood is drunk; the path of blood begins. {Describe()}.");
        }

        private static void ShowCalling(string titleId, string textId)
        {
            try
            {
                InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered(titleId), SotorText.Rendered(textId),
                    true, false, SotorText.Rendered("sotor_str_accept"), "", null, null));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: the calling popup failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public void Accept()
        {
            if (Step != SotorPathStep.Called) return;
            _step = (int)SotorPathStep.Accepted;
            _stage = 1;
            SetFlag(KReported, false);
            SotorLog.Info($"Mythic paths: the mentor was accepted. {Describe()}.");

            if (Path == SotorPath.Vampire) SotorAgelessVampires.Refresh();
            RefreshQuest();
        }

        public void Close(bool killed, bool attacked = false)
        {
            if (Step != SotorPathStep.Called) return;
            SotorPath was = Path;
            if (was == SotorPath.Lich) SetFlag(KLichClosed, true);
            if (was == SotorPath.Vampire) SetFlag(KBloodClosed, true);
            if (was == SotorPath.Lich) SotorMythicQuest.Active(SotorPath.Lich)?.EndClosed(killed, attacked);
            if (was == SotorPath.Vampire) SotorMythicQuest.Active(SotorPath.Vampire)?.EndClosed(killed, attacked);
            _path = 0;
            _step = 0;
            _stage = 0;
            string how = killed ? "the mentor was killed" : attacked ? "the mentor was attacked and the fight lost" : "the mentor was refused";
            SotorLog.Info($"Mythic paths: the {was} path is closed for good ({how}). {Describe()}.");
        }

        public bool StageTaskDone()
        {
            Hero main = Hero.MainHero;
            if (Step != SotorPathStep.Accepted || main == null) return false;
            if (Path == SotorPath.Lich)
            {
                switch (_stage)
                {
                    case LichSouls: return Get(KSouls) >= SoulsTarget;
                    case LichLords: return Get(KLords) >= LordsTarget;
                    case LichSanctum: return !string.IsNullOrEmpty(_sanctum);

                    case LichTomes: return KnownSpells(main) >= SpellsTarget && KnownEnchantments(main) >= EnchantsTarget
                                           && TomeScrollsHeld() >= TomeScrollsTarget;
                    case LichPhylactery: return SotorPhylactery.CanHandOver(this);
                    case LichSpouse: return Get(KSpouseGiven) > 0;
                    default: return false;
                }
            }
            if (Path == SotorPath.Vampire)
            {
                switch (_stage)
                {
                    case BloodFeed: return Get(KFed) >= FeedTarget;
                    case BloodHunt: return Get(KHunt) >= HuntTarget;
                    case BloodLair: return !string.IsNullOrEmpty(_lair);
                    case BloodThralls: return _thralls.Count >= ThrallsTarget || Get(KThralls) >= ThrallsTarget;
                    case BloodRoyal: return Get(KRoyalTurned) > 0;
                    case BloodDuel: return Get(KDuelWon) > 0;
                    default: return false;
                }
            }
            return false;
        }

        public void Advance()
        {
            if (Step != SotorPathStep.Accepted) return;
            int finished = _stage;
            _stage++;

            if (Path == SotorPath.Lich && _stage == LichSanctum) EnsureABarrow(false);
            SotorMythicRewards.OnStageSignedOff(Path, finished);
            SotorLog.Info($"Mythic paths: stage {finished} signed off; now stage {_stage}. {Describe()}.");
            RefreshQuest();
        }

        public void Rise()
        {
            if (Step != SotorPathStep.Accepted) return;
            _step = (int)SotorPathStep.Risen;
            SotorLog.Info($"Mythic paths: RISEN. {Describe()}.");
            if (Path == SotorPath.Lich) SotorMythicQuest.Active(SotorPath.Lich)?.EndRisen();
            if (Path == SotorPath.Vampire) SotorMythicQuest.Active(SotorPath.Vampire)?.EndRisen();
        }

        public void SetSanctum(string settlementId)
        {
            _sanctum = settlementId ?? "";
            SotorLog.Info($"Mythic paths: the Hidden Sanctum is now '{_sanctum}'.");
            RefreshQuest();
        }

        public void SetLair(string settlementId)
        {
            _lair = settlementId ?? "";
            SotorLog.Info($"Mythic paths: the lair is now under '{_lair}'.");
            RefreshQuest();
        }

        public string RoyalSpouseId => _royalSpouse;

        public void NoteRoyalMarriage(Hero spouse)
        {
            _royalSpouse = spouse?.StringId ?? "";
            _royalKingdom = spouse?.Clan?.Kingdom?.StringId ?? "";
            SotorLog.Info($"Mythic paths: married into royal blood: {spouse?.Name} ({_royalSpouse}) of {_royalKingdom}.");
        }

        public TextObject RoyalKingdomName(Hero spouse)
        {
            try
            {
                if (spouse != null && spouse.StringId == _royalSpouse && !string.IsNullOrEmpty(_royalKingdom))
                {
                    foreach (var k in TaleWorlds.CampaignSystem.Kingdom.All)
                    {
                        if (k.StringId == _royalKingdom) return k.Name;
                    }
                }
                return SotorBloodKissBehavior.RoyalClanOf(spouse)?.Kingdom?.Name ?? TextObject.GetEmpty();
            }
            catch
            {
                return TextObject.GetEmpty();
            }
        }

        public void AddThrall(Hero thrall)
        {
            if (thrall == null || _thralls.Contains(thrall.StringId)) return;
            _thralls.Add(thrall.StringId);
            if (Path == SotorPath.Vampire && Step == SotorPathStep.Accepted) Add(KThralls, 1);
            SotorAgelessVampires.Refresh();
            RefreshQuest();
        }

        public static bool IsThrall(Hero hero)
        {
            var b = Current;
            return hero != null && b != null && b._thralls.Contains(hero.StringId);
        }

        public void OnFed(int count)
        {
            if (count <= 0 || !CanFeed(Hero.MainHero)) return;
            Add(KFed, count);
            RefreshQuest();
        }

        public void OnHuntKill(bool stealth)
        {
            if (!IsVampire(Hero.MainHero) || _stage != BloodHunt || Step != SotorPathStep.Accepted) return;
            Add(KHunt, stealth ? StealthKillWorth : 1);
            if (Get(KHunt) % 50 == 0 || stealth) RefreshQuest();
        }

        public void RefreshQuest()
        {
            try
            {
                if (Path == SotorPath.Lich) SotorMythicQuest.Active(SotorPath.Lich)?.Refresh(this);
                if (Path == SotorPath.Vampire) SotorMythicQuest.Active(SotorPath.Vampire)?.Refresh(this);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic paths: the journal refresh failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public string DebugBegin(SotorPath path)
        {
            CheckOwner();
            if (path == SotorPath.None) return "Say lich or vampire.";
            _path = (int)path;
            _step = (int)SotorPathStep.Called;
            _stage = 0;
            SotorMythicQuest.Begin(path);
            RefreshQuest();
            return "Begun: " + Describe();
        }

        public string DebugSetStage(int stage)
        {
            if (Path == SotorPath.None) return "No path yet (sotor.mythic_begin lich|vampire).";
            int last = Path == SotorPath.Lich ? LichAscension : BloodCoffin;
            _step = (int)SotorPathStep.Accepted;
            _stage = Math.Max(1, Math.Min(last, stage));
            RefreshQuest();
            return "Stage set: " + Describe();
        }

        public string DebugCompleteTask()
        {
            if (Step != SotorPathStep.Accepted) return "Not on a stage. " + Describe();
            if (Path == SotorPath.Lich)
            {
                switch (_stage)
                {
                    case LichSouls: _n[KSouls] = Math.Max(Get(KSouls), SoulsTarget); break;
                    case LichLords: _n[KLords] = Math.Max(Get(KLords), LordsTarget); break;
                    case LichPhylactery: SotorPhylactery.DebugFill(this); break;
                    case LichSpouse: SetFlag(KSpouseGiven, true); break;
                    default: return "This stage's task cannot be faked here (a barrow, the spells and enchantments): do it in game. " + Describe();
                }
            }
            else
            {
                switch (_stage)
                {
                    case BloodFeed: _n[KFed] = Math.Max(Get(KFed), FeedTarget); break;
                    case BloodHunt: _n[KHunt] = Math.Max(Get(KHunt), HuntTarget); break;
                    case BloodThralls: _n[KThralls] = Math.Max(Get(KThralls), ThrallsTarget); break;
                    case BloodRoyal: SetFlag(KRoyalTurned, true); break;
                    default: return "This stage's task cannot be faked here (the lair, the duel): do it in game. " + Describe();
                }
            }
            RefreshQuest();
            return "Task done, go to your mentor: " + Describe();
        }

        public string DebugReset()
        {
            SotorMythicQuest.Active(SotorPath.Lich)?.EndWithDeath();
            SotorMythicQuest.Active(SotorPath.Vampire)?.EndWithDeath();
            _path = 0;
            _step = 0;
            _stage = 0;
            _n = new Dictionary<string, int>();
            SotorMythicMenus.UnnameSanctum(_sanctum);
            _sanctum = "";
            _lair = "";
            _royalSpouse = "";
            _firstLord = "";
            return "Reset (the race stays until the next load): " + Describe();
        }

        public void DebugSetSanctum(string id) => SetSanctum(id);

        public int TomeScrollsHeld() => Get(KTomeScrolls) + SotorPhylactery.CountInPacks(SotorPhylactery.ArcaneScrollId);

        public void TakeTomeScrolls()
        {
            int owed = Math.Max(0, TomeScrollsTarget - Get(KTomeScrolls));
            int taken = SotorPhylactery.TakeFromPacks(SotorPhylactery.ArcaneScrollId, owed);
            Add(KTomeScrolls, taken);
            SotorLog.Info($"Mythic paths: {taken} Arcane Scroll(s) given for the Ancient Lich's library.");
        }

        public static int KnownSpells(Hero hero)
        {
            var spells = hero?.GetExtendedInfo()?.AcquiredSpells;
            if (spells == null) return 0;
            int n = 0;
            foreach (string id in spells)
            {
                if (id == null) continue;
                if (AbilitySystem.AbilityFactory.GetTemplate(id)?.BelongsToLoreID == AbilitySystem.SotorLores.MinorMagic) continue;
                n++;
            }
            return n;
        }

        public static int KnownEnchantments(Hero hero)
        {
            var info = hero?.GetExtendedInfo();
            return info?.AllKnownBlueprints?.Count ?? 0;
        }

        public static void OnStudied(Hero hero)
        {
            var b = Current;
            if (b == null || hero == null || hero != Hero.MainHero) return;
            if (b.Path != SotorPath.Lich || b.Step != SotorPathStep.Accepted || b._stage != LichTomes) return;
            b.RefreshQuest();
        }
    }
}
