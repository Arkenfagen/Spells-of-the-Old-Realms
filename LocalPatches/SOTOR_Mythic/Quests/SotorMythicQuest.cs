using System;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.SaveSystem;

namespace SOTOR.Quests
{

    public class SotorMythicQuest : QuestBase
    {
        [SaveableField(1)] private int _path;
        [SaveableField(2)] private int _loggedStage = -1;
        [SaveableField(3)] private JournalLog _a;
        [SaveableField(4)] private JournalLog _b;
        [SaveableField(5)] private JournalLog _c;
        [SaveableField(6)] private JournalLog _d;
        [SaveableField(7)] private JournalLog _e;
        [SaveableField(8)] private int _returnStage = -1;

        [SaveableField(9)] private JournalLog _f;

        [SaveableField(10)] private int _loggedBeat;

        [SaveableField(11)] private int _risenBeat;
        [SaveableField(12)] private int _gmStage;
        [SaveableField(13)] private int _gmRounds;

        [SaveableField(14)] private int _royalCounters;

        public SotorMythicQuest(SotorPath path)
            : base("sotor_mythic_" + (path == SotorPath.Lich ? "ascension" : "blood") + "_" + (Hero.MainHero?.StringId ?? "x"),
                   Hero.MainHero, CampaignTime.Never, 0)
        {
            _path = (int)path;
        }

        public SotorPath Path => (SotorPath)_path;

        public override TextObject Title => SotorText.GetObject(Path == SotorPath.Lich ? "sotor_myth_lich_title" : "sotor_myth_blood_title");

        public override bool IsRemainingTimeHidden =>
            !(Path == SotorPath.Lich && (_gmStage == SotorGravemootQuest.Raised || _gmStage == SotorGravemootQuest.Pitched))
            || QuestDueTime.Equals(CampaignTime.Never);

        public override string SpecialQuestType => "SotorMythicQuest";

        protected override void SetDialogs()
        {
        }

        protected override void InitializeQuestOnGameLoad()
        {
            SotorLog.Info($"Mythic quest: {Path} survived the load (logged stage {_loggedStage}).");
        }

        protected override void OnStartQuest()
        {
            SotorLog.Info($"Mythic quest: {Path} started.");
        }

        protected override void RegisterEvents()
        {
        }

        public void Refresh(SotorMythicPathBehavior b)
        {
            if (b == null || IsFinalized) return;
            if (Path == SotorPath.Lich && !string.IsNullOrEmpty(b.SanctumId)) UntrackBarrows();
            if (b.Step == SotorPathStep.Called)
            {
                if (_loggedStage != 0)
                {
                    _loggedStage = 0;

                    _a = AddLog(SotorText.GetObject(Path == SotorPath.Lich ? "sotor_myth_lich_log_calling" : "sotor_myth_blood_log_calling"), true);
                }
                return;
            }
            if (b.Step == SotorPathStep.Risen && Path == SotorPath.Lich)
            {
                RefreshRisen(b);
                return;
            }
            if (b.Step != SotorPathStep.Accepted) return;

            int beat = LogBeat(b);
            if (_loggedStage != b.Stage)
            {
                _loggedStage = b.Stage;
                _loggedBeat = beat;
                _a = _b = _c = _d = _e = _f = null;
                AddStageLogs(b);
            }
            else if (_loggedBeat != beat)
            {
                _loggedBeat = beat;
                AddBeatLogs(b, beat);
            }
            UpdateCounters(b);

            if (b.StageTaskDone() && _returnStage != b.Stage && b.Get(SotorMythicPathBehavior.KIntroOwed) != b.Stage)
            {
                _returnStage = b.Stage;
                AddLog(ReturnLine(b));
            }
        }

        private TextObject ReturnLine(SotorMythicPathBehavior b)
        {
            if (Path == SotorPath.Lich)
            {

                if (b.LichInChamber) return SotorText.GetObject("sotor_myth_lich_log_return_chamber");
                return SotorText.GetObject(b.LichInSanctum ? "sotor_myth_lich_log_return_sanctum" : "sotor_myth_lich_log_return");
            }
            return SotorText.GetObject(string.IsNullOrEmpty(b.LairId) ? "sotor_myth_blood_log_return" : "sotor_myth_blood_log_return_lair");
        }

        private const bool Quiet = true;

        private void AddStageLogs(SotorMythicPathBehavior b)
        {
            Hero main = Hero.MainHero;
            if (Path == SotorPath.Lich)
            {
                switch (b.Stage)
                {
                    case SotorMythicPathBehavior.LichSouls:
                        _a = Counter("sotor_myth_lich_log_souls", "sotor_myth_ctr_souls", b.Get(SotorMythicPathBehavior.KSouls), SotorMythicPathBehavior.SoulsTarget);
                        break;
                    case SotorMythicPathBehavior.LichLords:
                        _a = Counter("sotor_myth_lich_log_lords", "sotor_myth_ctr_lords", b.Get(SotorMythicPathBehavior.KLords), SotorMythicPathBehavior.LordsTarget);
                        break;
                    case SotorMythicPathBehavior.LichTomes:
                        AddBeatLogs(b, LogBeat(b));
                        break;
                    case SotorMythicPathBehavior.LichSanctum:

                        _a = AddLog(SotorText.GetObject(SotorRestlessCryptBehavior.CanMakeBarrows ? "sotor_myth_lich_log_sanctum" : "sotor_myth_lich_log_sanctum_hideout"), Quiet);
                        break;
                    case SotorMythicPathBehavior.LichPhylactery:
                    case SotorMythicPathBehavior.LichSpouse:
                        AddBeatLogs(b, LogBeat(b));
                        break;
                    case SotorMythicPathBehavior.LichAscension:
                        _a = AddLog(SotorText.GetObject("sotor_myth_lich_log_ascension"), Quiet);
                        break;
                }
                return;
            }
            switch (b.Stage)
            {
                case SotorMythicPathBehavior.BloodFeed:
                    _a = Counter("sotor_myth_blood_log_feed", "sotor_myth_ctr_fed", b.Get(SotorMythicPathBehavior.KFed), SotorMythicPathBehavior.FeedTarget);
                    break;
                case SotorMythicPathBehavior.BloodHunt:
                    _a = Counter("sotor_myth_blood_log_hunt", "sotor_myth_ctr_hunt", b.Get(SotorMythicPathBehavior.KHunt), SotorMythicPathBehavior.HuntTarget);
                    break;
                case SotorMythicPathBehavior.BloodLair:
                    _a = AddLog(SotorText.GetObject("sotor_myth_blood_log_lair"), Quiet);
                    break;
                case SotorMythicPathBehavior.BloodThralls:
                    _a = Counter("sotor_myth_blood_log_thralls", "sotor_myth_ctr_thralls", b.Get(SotorMythicPathBehavior.KThralls), SotorMythicPathBehavior.ThrallsTarget);
                    break;
                case SotorMythicPathBehavior.BloodRoyal:
                    _a = AddLog(SotorText.GetObject("sotor_myth_blood_log_royal"), Quiet);
                    break;
                case SotorMythicPathBehavior.BloodDuel:
                    _a = AddLog(SotorText.GetObject("sotor_myth_blood_log_duel"), Quiet);
                    break;
                case SotorMythicPathBehavior.BloodCoffin:
                    _a = AddLog(SotorText.GetObject("sotor_myth_blood_log_coffin"), Quiet);
                    break;
            }
        }

        private static int LogBeat(SotorMythicPathBehavior b)
        {

            if (b.Path == SotorPath.Vampire) return CampaignBehaviors.SotorBloodPath.Step;
            if (b.Path != SotorPath.Lich) return 0;
            if (b.Stage == SotorMythicPathBehavior.LichTomes)
                return b.Get(SotorMythicPathBehavior.KIntroOwed) == SotorMythicPathBehavior.LichTomes ? 1 : 0;
            if (b.Stage == SotorMythicPathBehavior.LichPhylactery)
            {
                int step = b.PhylStep;
                if (step == SotorMythicPathBehavior.PhylChapter) return 1;
                if (step == SotorMythicPathBehavior.PhylCram || step == SotorMythicPathBehavior.PhylShown) return 2;
                return 0;
            }
            if (b.Stage == SotorMythicPathBehavior.LichSpouse)
                return b.Get(SotorMythicPathBehavior.KIntroOwed) == SotorMythicPathBehavior.LichSpouse ? 1 : 0;
            return 0;
        }

        private void AddBeatLogs(SotorMythicPathBehavior b, int beat)
        {
            if (Path == SotorPath.Vampire)
            {
                AddBloodBeatLogs(beat);
                return;
            }
            if (Path != SotorPath.Lich) return;
            if (b.Stage == SotorMythicPathBehavior.LichTomes)
            {

                Hero main = Hero.MainHero;
                if (beat == 1) AddLog(SotorText.GetObject("sotor_myth_lich_log_return_sanctum"), Quiet);
                else if (_a == null)
                {
                    AddLog(SotorText.GetObject("sotor_myth_lich_log_education"), Quiet);
                    _a = LabelCounter("sotor_myth_ctr_spells", SotorMythicPathBehavior.KnownSpells(main), SotorMythicPathBehavior.SpellsTarget);
                    _b = LabelCounter("sotor_myth_ctr_enchants", SotorMythicPathBehavior.KnownEnchantments(main), SotorMythicPathBehavior.EnchantsTarget);
                    _c = LabelCounter("sotor_myth_ctr_phyl_scrolls", b.TomeScrollsHeld(), SotorMythicPathBehavior.TomeScrollsTarget);
                }
            }
            else if (b.Stage == SotorMythicPathBehavior.LichPhylactery)
            {
                if (beat == 1) AddLog(SotorText.GetObject("sotor_myth_lich_log_wait_chapter"), Quiet);
                else if (beat == 2) AddLog(SotorText.GetObject("sotor_myth_lich_log_wait_cram"), Quiet);
                else if (_a == null) AddPhylacteryCounters(b);
            }
            else if (b.Stage == SotorMythicPathBehavior.LichSpouse)
            {
                if (beat == 1) AddLog(SotorText.GetObject("sotor_myth_lich_log_wait_phylactery"), Quiet);
                else if (_a == null) _a = AddLog(SotorText.GetObject("sotor_myth_lich_log_spouse"), Quiet);
            }
        }

        public void Journal(TextObject text, bool shown = false)
        {
            if (text == null) return;
            string now = text.ToString();
            if (!string.IsNullOrEmpty(now)) AddLog(new TextObject(now), !shown);
        }

        public void EndAscended(TextObject line)
        {
            if (IsFinalized) return;
            if (line != null) AddLog(line);
            CompleteQuestWithSuccess();
            SotorLog.Info("Mythic quest: the Path of Blood succeeded (the ascension).");
        }

        private void AddBloodBeatLogs(int step)
        {
            string id = "sotor_vp2_log_" + step;
            TextObject text = SotorText.GetObject(id, "");
            if (text == null || string.IsNullOrEmpty(text.Value)) return;
            AddLog(text, Quiet);
            if (step == CampaignBehaviors.SotorBloodPath.House)
                _b = LabelCounter("sotor_vp2_ctr_lords", CampaignBehaviors.SotorBloodPath.LordsCounted, CampaignBehaviors.SotorBloodPath.LordsNeeded);
            else if (step == CampaignBehaviors.SotorBloodPath.DragonBlood)
                _c = LabelCounter("sotor_vp2_ctr_blood", SotorPhylactery.CountInPacks(SotorPhylactery.DragonBloodId), CampaignBehaviors.SotorBloodPath.VialsNeeded);
            else if (step == CampaignBehaviors.SotorBloodPath.Furnishing)
                AddHandsCounters();
        }

        private void AddHandsCounters()
        {
            int bits = CampaignBehaviors.SotorBloodPath.Get(CampaignBehaviors.SotorBloodPath.KNotables);
            _d = LabelCounter("sotor_vp2_ctr_smith", (bits & 1) != 0 ? 1 : 0, 1);
            _e = LabelCounter("sotor_vp2_ctr_merchant", (bits & 2) != 0 ? 1 : 0, 1);
            _f = LabelCounter("sotor_vp2_ctr_steward", (bits & 4) != 0 ? 1 : 0, 1);
        }

        private void RoyalCounters()
        {
            Clan mine = Clan.PlayerClan;
            Kingdom realm = mine?.Kingdom;

            bool kingRoad = CampaignBehaviors.SotorRoyalCourtship.KingRoad;
            int sworn = kingRoad || (realm != null && realm.RulingClan != mine && !mine.IsUnderMercenaryService) ? 1 : 0;
            int won = 0;
            try
            {
                foreach (Hero h in Hero.AllAliveHeroes)
                    if (CampaignBehaviors.SotorRoyalCourtship.IsRoyalTarget(h) && CampaignBehaviors.SotorRoyalCourtship.Agreed(h)) { won = 1; break; }
            }
            catch { }
            if (_royalCounters == 0)
            {

                AddLog(SotorText.GetObject(kingRoad ? "sotor_vp2_log_royal_king" : "sotor_vp2_log_royal"), Quiet);
                _d = kingRoad ? null : LabelCounter("sotor_vp2_ctr_vassal", sworn, 1);
                _e = LabelCounter("sotor_vp2_ctr_royal", won, 1);
                _royalCounters = 1;
                return;
            }
            Set(_d, sworn, 1);
            Set(_e, won, 1);
        }

        private void AddPhylacteryCounters(SotorMythicPathBehavior b)
        {
            AddLog(SotorText.GetObject("sotor_myth_lich_log_phylactery"), Quiet);

            _a = LabelCounter("sotor_myth_ctr_phyl_items", SotorPhylactery.ItemsFed(b), SotorPhylactery.ItemsTarget);
            _b = LabelCounter("sotor_myth_ctr_phyl_blood", SotorPhylactery.Held(b, SotorPhylactery.KBlood, SotorPhylactery.DragonBloodId), SotorPhylactery.BloodTarget);
            _c = LabelCounter("sotor_myth_ctr_phyl_dust", SotorPhylactery.Held(b, SotorPhylactery.KDust, SotorPhylactery.WarpstoneDustId), SotorPhylactery.DustTarget);
            _d = LabelCounter("sotor_myth_ctr_phyl_gems", SotorPhylactery.Held(b, SotorPhylactery.KGems, SotorPhylactery.GemstoneId), SotorPhylactery.GemsTarget);
            _e = LabelCounter("sotor_myth_ctr_phyl_amber", SotorPhylactery.Held(b, SotorPhylactery.KAmber, SotorPhylactery.AmberId), SotorPhylactery.AmberTarget);
            _f = LabelCounter("sotor_myth_ctr_phyl_water", SotorPhylactery.Held(b, SotorPhylactery.KWater, SotorPhylactery.BlessedWaterId), SotorPhylactery.WaterTarget);
        }

        private JournalLog LabelCounter(string labelId, int current, int target)
        {
            return AddDiscreteLog(TextObject.GetEmpty(), SotorText.GetObject(labelId), Math.Min(current, target), target, null, Quiet);
        }

        private JournalLog Counter(string textId, string counterId, int current, int target)
        {
            TextObject text = SotorText.GetObject(textId);
            text.SetTextVariable("TARGET", target);
            var counter = SotorText.GetObject(counterId);
            return AddDiscreteLog(text, counter, Math.Min(current, target), target, null, Quiet);
        }

        private void UpdateCounters(SotorMythicPathBehavior b)
        {
            Hero main = Hero.MainHero;
            if (Path == SotorPath.Lich)
            {
                switch (b.Stage)
                {
                    case SotorMythicPathBehavior.LichSouls: Set(_a, b.Get(SotorMythicPathBehavior.KSouls), SotorMythicPathBehavior.SoulsTarget); break;
                    case SotorMythicPathBehavior.LichLords: Set(_a, b.Get(SotorMythicPathBehavior.KLords), SotorMythicPathBehavior.LordsTarget); break;
                    case SotorMythicPathBehavior.LichTomes:
                        Set(_a, SotorMythicPathBehavior.KnownSpells(main), SotorMythicPathBehavior.SpellsTarget);
                        Set(_b, SotorMythicPathBehavior.KnownEnchantments(main), SotorMythicPathBehavior.EnchantsTarget);
                        Set(_c, b.TomeScrollsHeld(), SotorMythicPathBehavior.TomeScrollsTarget);
                        break;
                    case SotorMythicPathBehavior.LichPhylactery:
                        Set(_a, SotorPhylactery.ItemsFed(b), SotorPhylactery.ItemsTarget);
                        Set(_b, SotorPhylactery.Held(b, SotorPhylactery.KBlood, SotorPhylactery.DragonBloodId), SotorPhylactery.BloodTarget);
                        Set(_c, SotorPhylactery.Held(b, SotorPhylactery.KDust, SotorPhylactery.WarpstoneDustId), SotorPhylactery.DustTarget);
                        Set(_d, SotorPhylactery.Held(b, SotorPhylactery.KGems, SotorPhylactery.GemstoneId), SotorPhylactery.GemsTarget);
                        Set(_e, SotorPhylactery.Held(b, SotorPhylactery.KAmber, SotorPhylactery.AmberId), SotorPhylactery.AmberTarget);
                        Set(_f, SotorPhylactery.Held(b, SotorPhylactery.KWater, SotorPhylactery.BlessedWaterId), SotorPhylactery.WaterTarget);
                        break;
                }
                return;
            }
            switch (b.Stage)
            {
                case SotorMythicPathBehavior.BloodFeed:
                    Set(_a, b.Get(SotorMythicPathBehavior.KFed), SotorMythicPathBehavior.FeedTarget);
                    Set(_b, CampaignBehaviors.SotorBloodPath.LordsCounted, CampaignBehaviors.SotorBloodPath.LordsNeeded);
                    if (CampaignBehaviors.SotorBloodPath.Step == CampaignBehaviors.SotorBloodPath.DragonBlood)
                        Set(_c, SotorPhylactery.CountInPacks(SotorPhylactery.DragonBloodId), CampaignBehaviors.SotorBloodPath.VialsNeeded);
                    if (CampaignBehaviors.SotorBloodPath.Step == CampaignBehaviors.SotorBloodPath.RoyalOrders) RoyalCounters();
                    if (CampaignBehaviors.SotorBloodPath.Step == CampaignBehaviors.SotorBloodPath.Furnishing)
                    {
                        if (_d == null) AddHandsCounters();
                        int bits = CampaignBehaviors.SotorBloodPath.Get(CampaignBehaviors.SotorBloodPath.KNotables);
                        Set(_d, (bits & 1) != 0 ? 1 : 0, 1);
                        Set(_e, (bits & 2) != 0 ? 1 : 0, 1);
                        Set(_f, (bits & 4) != 0 ? 1 : 0, 1);
                    }
                    break;
                case SotorMythicPathBehavior.BloodHunt: Set(_a, b.Get(SotorMythicPathBehavior.KHunt), SotorMythicPathBehavior.HuntTarget); break;
                case SotorMythicPathBehavior.BloodThralls: Set(_a, b.Get(SotorMythicPathBehavior.KThralls), SotorMythicPathBehavior.ThrallsTarget); break;
            }
        }

        private static readonly System.Reflection.FieldInfo RangeField = typeof(JournalLog).GetField("Range");

        private static void Set(JournalLog log, int current, int target)
        {
            if (log == null) return;
            if (log.Range != target && RangeField != null)
            {
                try
                {
                    RangeField.SetValue(log, target);
                }
                catch
                {

                }
            }
            int v = Math.Min(current, target);
            if (log.CurrentProgress != v) log.UpdateCurrentProgress(v);
        }

        public void Track(TaleWorlds.CampaignSystem.Settlements.Settlement s)
        {
            if (s != null && !IsTracked(s)) AddTrackedObject(s);
        }

        public void Untrack(TaleWorlds.CampaignSystem.Settlements.Settlement s)
        {
            if (s != null && IsTracked(s)) RemoveTrackedObject(s);
        }

        public void TrackOnlyHideout(TaleWorlds.CampaignSystem.Settlements.Settlement keep)
        {
            if (keep == null) return;
            var tracked = Campaign.Current?.QuestManager?.GetAllTrackedObjectsOfAQuest(this);
            if (tracked != null)
            {
                foreach (var o in tracked.ToArray())
                {
                    if (o is TaleWorlds.CampaignSystem.Settlements.Settlement s && s.IsHideout && s != keep)
                    {
                        RemoveTrackedObject(s);
                        SotorLog.Info($"Mythic quest: the marker on {s.StringId} moved to the Servant Necromancer's barrow {keep.StringId}.");
                    }
                }
            }
            Track(keep);
        }

        public void TrackParty(TaleWorlds.CampaignSystem.Party.MobileParty p)
        {
            if (p == null) return;
            if (!IsTrackEnabled)
            {
                ToggleTrackedObjects();
                SotorLog.Info("Mythic quest: the Path of Ascension's tracking was off; switched on for the Rival Lich's army.");
            }
            if (!IsTracked(p)) AddTrackedObject(p);
        }

        public void UntrackParty(TaleWorlds.CampaignSystem.Party.MobileParty p)
        {
            if (p != null && IsTracked(p)) RemoveTrackedObject(p);
        }

        private const int RbWaitRival = 1, RbWord = 2, RbHunt = 3, RbReturn = 4, RbWaitInvite = 5, RbInviteWord = 6, RbGravemoot = 7;

        private static int RisenBeat(SotorMythicPathBehavior b)
        {
            if (b.Get(SotorMythicPathBehavior.KAwake) == 0) return 0;
            int rival = SotorRivalLich.State;
            if (rival == SotorRivalLich.Waiting) return SotorRivalLich.WaitOver ? RbWord : RbWaitRival;
            if (rival == SotorRivalLich.Hunting) return RbHunt;
            if (rival != SotorRivalLich.Won) return 0;
            if (b.Get(SotorMythicPathBehavior.KVisitorMet) == 0) return RbReturn;
            if (b.Get(SotorGravemootInvitation.KInvite) > 0 || b.Get(SotorMythicPathBehavior.KGravemootDone) > 0) return RbGravemoot;

            if (SotorServantInterlude.HoldsInvitation) return RbReturn;
            if (AbilitySystem.Missions.SotorMythicBaseMission.VisitorStillHere
                || (int)CampaignTime.Now.ToHours < b.Get(SotorGravemootInvitation.KInviteDue)) return RbWaitInvite;
            return RbInviteWord;
        }

        private void RefreshRisen(SotorMythicPathBehavior b)
        {
            int beat = RisenBeat(b);
            if (beat <= _risenBeat) return;
            _risenBeat = beat;
            switch (beat)
            {
                case RbWaitRival:
                case RbWaitInvite:
                    AddLog(SotorText.GetObject("sotor_myth_lich_log_wait_events"), Quiet);
                    break;
                case RbWord:
                case RbInviteWord:
                    AddLog(SotorText.GetObject("sotor_myth_lich_log_word"));
                    break;
                case RbHunt:
                    AddLog(SotorText.GetObject("sotor_myth_lich_log_rival"), Quiet);
                    break;
                case RbReturn:
                    AddLog(SotorText.GetObject("sotor_myth_lich_log_return_sanctum"));
                    break;
            }
            SotorLog.Info($"Mythic quest: the risen lich's beat {beat}.");
        }

        internal void InterludeEnded()
        {
            if (_risenBeat > RbReturn && _risenBeat < RbGravemoot)
            {
                SotorLog.Info($"Mythic quest: the interlude is over; the risen beat steps back from {_risenBeat} to wait for the invitation again.");
                _risenBeat = RbReturn;
            }
        }

        internal void GmBegin()
        {
            _gmStage = SotorGravemootQuest.Raised;
            _gmRounds = 0;
            ChangeQuestDueTime(CampaignTime.HoursFromNow(SotorGravemootInvitation.InviteDays * 24));
            SotorLog.Info("Mythic quest: the Gravemoot's invitation raised; its days run.");
        }

        private void GmWrite(int stage, string lineId)
        {
            _gmStage = stage;
            AddLog(SotorText.GetObject(lineId), Quiet);
            SotorLog.Info($"Mythic quest: the Gravemoot's stage {stage} ({lineId}).");
        }

        internal void GmPitched()
        {
            if (_gmStage >= SotorGravemootQuest.Pitched) return;
            GmWrite(SotorGravemootQuest.Pitched, "sotor_gq_pitched");
        }

        internal void GmToMarket()
        {
            ChangeQuestDueTime(CampaignTime.Never);
            GmWrite(SotorGravemootQuest.AtMarket, "sotor_gq_market");
        }

        internal void GmEntered()
        {
            if (_gmStage >= SotorGravemootQuest.InTournament) return;
            GmWrite(SotorGravemootQuest.InTournament, "sotor_gq_tournament");
        }

        internal void GmRound(int round, bool won)
        {
            if (round < 1 || round > 5 || (_gmRounds & (1 << round)) != 0) return;
            _gmRounds |= 1 << round;
            AddLog(SotorGravemootQuest.RoundLine(round, won), Quiet);
        }

        internal void GmResultHeard()
        {
            if (_gmStage >= SotorGravemootQuest.ResultKnown) return;
            GmWrite(SotorGravemootQuest.ResultKnown, "sotor_gq_go_home");
        }

        internal void GmWentHome(AbilitySystem.Missions.SotorGravemootMarket.Result outcome)
        {
            switch (outcome)
            {
                case AbilitySystem.Missions.SotorGravemootMarket.Result.YouWon:
                    AddLog(SotorText.GetObject("sotor_gq_end_won"));
                    CompleteQuestWithSuccess();
                    SotorLog.Info("Mythic quest: the Path of Ascension succeeded (the grand prize won).");
                    return;
                case AbilitySystem.Missions.SotorGravemootMarket.Result.VashWon:
                    CompleteQuestWithFail(SotorText.GetObject("sotor_gq_end_vash"));
                    return;
                case AbilitySystem.Missions.SotorGravemootMarket.Result.NebWon:
                    CompleteQuestWithFail(SotorText.GetObject("sotor_gq_end_neb"));
                    return;
            }
            if (_gmStage >= SotorGravemootQuest.AtMarket) GmWrite(SotorGravemootQuest.Pitched, "sotor_gq_left_early");
        }

        internal void GmTimeOut()
        {
            if (!IsFinalized) CompleteQuestWithTimeOut();
        }

        internal void GmCancel()
        {
            _gmStage = 0;
            _gmRounds = 0;
            ChangeQuestDueTime(CampaignTime.Never);
        }

        protected override void OnTimedOut()
        {
            if (Path == SotorPath.Lich && _gmStage >= SotorGravemootQuest.Raised && _gmStage <= SotorGravemootQuest.Pitched)
                AddLog(SotorText.GetObject("sotor_gq_timed_out"));
            SotorLog.Info($"Mythic quest: {Path} timed out (Gravemoot stage {_gmStage}).");
        }

        private void UntrackBarrows()
        {
            var tracked = Campaign.Current?.QuestManager?.GetAllTrackedObjectsOfAQuest(this);
            if (tracked == null || tracked.Count == 0) return;
            foreach (var o in tracked.ToArray())
            {
                if (o is TaleWorlds.CampaignSystem.Settlements.Settlement s && s.IsHideout && !SOTOR.CampaignBehaviors.SotorServantRoads.IsNotesBarrow(s))
                {
                    RemoveTrackedObject(s);
                    SotorLog.Info($"Mythic quest: the barrow marker on {s.StringId} removed (the Sanctum is claimed).");
                }
            }
        }

        public void EndWithDeath(bool retired = false)
        {
            if (IsFinalized) return;
            string end = retired ? "retired" : "death";
            CompleteQuestWithFail(SotorText.GetObject(Path == SotorPath.Lich ? "sotor_myth_lich_end_" + end : "sotor_myth_blood_end_" + end));
        }

        public void EndSlain(TextObject line)
        {
            if (IsFinalized) return;
            CompleteQuestWithFail(line);
        }

        public void EndClosed(bool killed, bool attacked = false)
        {
            if (IsFinalized) return;
            string id = Path == SotorPath.Lich
                ? (killed ? "sotor_myth_lich_end_killed" : attacked ? "sotor_myth_lich_end_attacked" : "sotor_myth_lich_end_refused")
                : (killed ? "sotor_myth_blood_end_killed" : "sotor_myth_blood_end_refused");
            CompleteQuestWithFail(SotorText.GetObject(id));
        }

        public void EndRisen()
        {
            if (IsFinalized) return;

            AddLog(SotorText.GetObject(Path == SotorPath.Lich ? "sotor_myth_lich_end_risen" : "sotor_myth_blood_end_risen"), Path == SotorPath.Lich);

            if (Path == SotorPath.Lich) return;
            CompleteQuestWithSuccess();
        }

        public static SotorMythicQuest Active(SotorPath path)
        {
            var manager = Campaign.Current?.QuestManager;
            if (manager == null) return null;
            foreach (var q in manager.Quests)
            {
                if (q is SotorMythicQuest m && !m.IsFinalized && m.Path == path) return m;
            }
            return null;
        }

        public static void Begin(SotorPath path)
        {
            if (Active(path) != null) return;
            try
            {
                var quest = new SotorMythicQuest(path);
                quest.StartQuest();
                quest.Refresh(SotorMythicPathBehavior.Current);

                var line = SotorText.GetObject("sotor_myth_quest_new");
                line.SetTextVariable("TITLE", quest.Title);
                InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic quest: starting {path} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
