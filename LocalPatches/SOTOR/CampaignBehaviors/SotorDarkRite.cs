using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Core.ImageIdentifiers;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorDarkRite
    {
        public const int BatchSize = 10;
        public const int BarrowBatchSize = 7;
        public const string ButcherSound = "event:/ui/inventory/animal_butcher";

        public enum RiteKind { Rite, Feeding }

        private static readonly KeyValuePair<string, int>[] FeedingBuckets =
        {
            new KeyValuePair<string, int>("sotor_blood_knight", 5),
            new KeyValuePair<string, int>("sotor_vampire_bloodsworn", 3),
            new KeyValuePair<string, int>("sotor_vampire_spawn", 0),
        };

        public static int BatchSizeFor(bool barrow)
        {
            int size = barrow ? BarrowBatchSize : BatchSize;
            if (SotorMythicHooks.RitesCheaper()) size--;
            return size;
        }

        private static readonly KeyValuePair<string, int>[] Buckets =
        {
            new KeyValuePair<string, int>("sotor_hex_wraith", 5),
            new KeyValuePair<string, int>("sotor_cairn_wraith", 3),
            new KeyValuePair<string, int>(SotorSpectralDead.SpiritHostId, 0),
        };

        public sealed class Offering
        {
            public readonly Dictionary<CharacterObject, int> Prisoners = new Dictionary<CharacterObject, int>();
            public int Count => Prisoners.Values.Sum();

            public void Add(CharacterObject troop, int n)
            {
                if (troop == null || n <= 0) return;
                Prisoners[troop] = (Prisoners.TryGetValue(troop, out int had) ? had : 0) + n;
            }
        }

        public sealed class Batch
        {
            public string TroopId;
            public readonly List<KeyValuePair<CharacterObject, int>> Victims = new List<KeyValuePair<CharacterObject, int>>();
            public int Count => Victims.Sum(v => v.Value);
        }

        private static bool CanOffer(CharacterObject troop)
        {
            return troop != null && !troop.IsHero && !SkeletonUpkeep.IsSkeletonChar(troop) && !SkeletonUpkeep.IsNecromancerOnly(troop);
        }

        public static bool HasOffering()
        {
            var prisoners = MobileParty.MainParty?.PrisonRoster;
            if (prisoners == null) return false;
            foreach (TroopRosterElement e in prisoners.GetTroopRoster())
            {
                if (e.Number > 0 && CanOffer(e.Character)) return true;
            }
            return false;
        }

        public static void OpenAltar(int batchSize, Action<Offering> onOffered, RiteKind kind = RiteKind.Rite)
        {
            try
            {
                if (MobileParty.MainParty == null || Game.Current?.GameStateManager == null) return;
                Offering offered = null;
                var state = Game.Current.GameStateManager.CreateState<PartyState>();
                state.IsDonating = false;
                state.PartyScreenMode = PartyScreenHelper.PartyScreenMode.Normal;
                var logic = new PartyScreenLogic();
                var data = PartyScreenLogicInitializationData.CreateBasicInitDataWithMainParty(
                    TroopRoster.CreateDummyTroopRoster(), TroopRoster.CreateDummyTroopRoster(),
                    PartyScreenLogic.TransferState.NotTransferable, PartyScreenLogic.TransferState.Transferable,
                    PartyScreenLogic.TransferState.NotTransferable,
                    (character, type, side, leftOwner) => type == PartyScreenLogic.TroopType.Prisoner && CanOffer(character),
                    PartyScreenHelper.PartyScreenMode.Normal,
                    leftPartyName: SotorText.GetObject("sotor_rite_altar"),
                    header: SotorText.GetObject("sotor_rite_pick_title"),
                    partyPresentationDoneButtonDelegate: (leftMembers, altar, rightMembers, cells, taken, released, isForced, leftParty, rightParty) =>
                    {

                        offered = new Offering();
                        foreach (TroopRosterElement e in altar.GetTroopRoster())
                        {
                            if (e.Character == null || e.Number <= 0) continue;
                            offered.Add(e.Character, e.Number);
                            cells.AddToCounts(e.Character, e.Number, false, e.WoundedNumber);
                        }
                        return true;
                    },
                    partyPresentationDoneButtonConditionDelegate: (leftMembers, altar, rightMembers, cells, leftLimit, rightLimit) =>
                    {

                        if (SoulsIn(altar) >= batchSize) return new Tuple<bool, TextObject>(true, null);
                        var reason = SotorText.GetObject("sotor_rite_altar_empty");
                        reason.SetTextVariable("COUNT", batchSize);
                        return new Tuple<bool, TextObject>(false, reason);
                    },
                    partyScreenClosedDelegate: (leftOwner, leftMembers, altar, rightOwner, rightMembers, cells, fromCancel) =>
                    {
                        if (fromCancel || offered == null || offered.Count <= 0) return;
                        if (kind == RiteKind.Feeding) PlayFeedSound();
                        else PlayButcherSound();
                        var o = offered;
                        SotorNextFrame.Run(() => onOffered?.Invoke(o));
                    },
                    isTroopUpgradesDisabled: true);
                logic.Initialize(data);
                state.PartyScreenLogic = logic;
                Game.Current.GameStateManager.PushState(state);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dark rite: the altar screen failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string FeedSound = "sotor_vampire_feed";

        public static void PlayFeedSound() => SotorSound.Play2D(FeedSound, FeedSound + ".ogg");

        private static void PlayButcherSound()
        {
            try
            {
                SoundEvent.PlaySound2D(ButcherSound);
            }
            catch
            {

            }
        }

        private sealed class Slot
        {
            public CharacterObject Troop;
            public int Left;
        }

        public static List<Batch> Plan(Offering o, int batchSize) => Plan(o, batchSize, Buckets);

        public static int SoulsOf(CharacterObject troop) => Math.Max(1, troop?.Tier ?? 1);

        public static int SoulsIn(TroopRoster roster)
        {
            int souls = 0;
            if (roster == null) return 0;
            foreach (TroopRosterElement e in roster.GetTroopRoster())
            {
                if (e.Character != null && e.Number > 0) souls += e.Number * SoulsOf(e.Character);
            }
            return souls;
        }

        public static List<Batch> Plan(Offering o, int batchSize, KeyValuePair<string, int>[] buckets)
        {
            var batches = new List<Batch>();
            if (o == null || batchSize <= 0) return batches;
            var pool = o.Prisoners.Where(kv => kv.Key != null && kv.Value > 0)
                .Select(kv => new Slot { Troop = kv.Key, Left = kv.Value })
                .OrderBy(s => s.Troop.Tier).ToList();
            foreach (var bucket in buckets)
            {
                int cost = batchSize * Math.Max(1, bucket.Value);
                while (pool.Where(s => s.Troop.Tier >= bucket.Value).Sum(s => s.Left * SoulsOf(s.Troop)) >= cost)
                {
                    var b = new Batch { TroopId = bucket.Key };
                    int paid = 0;
                    foreach (var s in pool)
                    {
                        if (paid >= cost) break;
                        if (s.Left <= 0 || s.Troop.Tier < bucket.Value) continue;
                        int worth = SoulsOf(s.Troop);
                        int take = Math.Min(s.Left, (cost - paid + worth - 1) / worth);
                        s.Left -= take;
                        paid += take * worth;
                        b.Victims.Add(new KeyValuePair<CharacterObject, int>(s.Troop, take));
                    }
                    batches.Add(b);
                }
            }
            return batches;
        }

        public static int FeedParty(MobileParty party)
        {
            TroopRoster cells = party?.PrisonRoster, members = party?.MemberRoster;
            if (cells == null || members == null || cells.TotalRegulars <= 0) return 0;
            int room = party.Party.PartySizeLimit - members.TotalManCount;
            if (room <= 0) return 0;
            var offering = new Offering();
            foreach (TroopRosterElement e in cells.GetTroopRoster())
            {
                if (e.Number > 0 && CanOffer(e.Character)) offering.Add(e.Character, e.Number);
            }
            if (offering.Count <= 0) return 0;
            int risen = 0;
            foreach (var b in Plan(offering, BatchSize, FeedingBuckets))
            {
                if (risen >= room) break;
                var troop = MBObjectManager.Instance.GetObject<CharacterObject>(b.TroopId);
                if (troop == null) continue;
                foreach (var v in b.Victims) TakeFromCells(cells, v.Key, v.Value);
                members.AddToCounts(troop, 1);
                risen++;
            }
            return risen;
        }

        public static CharacterObject TakeBatch(Batch b)
        {
            var cells = MobileParty.MainParty?.PrisonRoster;
            if (cells == null || b == null) return null;
            foreach (var v in b.Victims)
            {
                int index = cells.FindIndexOfTroop(v.Key);
                if (index < 0 || cells.GetElementCopyAtIndex(index).Number < v.Value) return null;
            }
            var spirit = MBObjectManager.Instance.GetObject<CharacterObject>(b.TroopId);
            if (spirit == null) return null;
            foreach (var v in b.Victims) TakeFromCells(cells, v.Key, v.Value);
            return spirit;
        }

        public static string Describe(TroopRoster risen)
        {
            var parts = new List<string>();
            foreach (TroopRosterElement e in risen.GetTroopRoster())
            {
                if (e.Character == null || e.Number <= 0) continue;
                var entry = SotorText.GetObject("sotor_rite_result_entry");
                entry.SetTextVariable("COUNT", e.Number);
                entry.SetTextVariable("NAME", e.Character.Name);
                parts.Add(entry.ToString());
            }
            return string.Join(", ", parts);
        }

        public sealed class Run
        {
            public readonly List<Batch> Batches;
            public readonly int Offered;
            public readonly int PerHour;
            public readonly float Hours;
            public readonly string Where;
            public readonly RiteKind Kind;
            public readonly TroopRoster Risen = TroopRoster.CreateDummyTroopRoster();
            public int Next { get; private set; }
            public int Killed { get; private set; }

            public bool PartyFull { get; private set; }
            private bool _fullSaid;

            public Run(Offering offering, int batchSize, Hero raiser, string where, RiteKind kind = RiteKind.Rite)
            {
                Kind = kind;
                Batches = Plan(offering, batchSize, kind == RiteKind.Feeding ? FeedingBuckets : Buckets);
                Offered = offering?.Count ?? 0;
                PerHour = kind == RiteKind.Feeding ? BatchesPerHour(raiser) : AscensionBatchesPerHour();
                Hours = Math.Max(1f, (float)Math.Ceiling(Batches.Count / (float)PerHour));
                Where = where;
                SotorLog.Info($"Dark rite at {where}: {Offered} prisoner(s) on the altar, {Batches.Count} spirit(s) at {batchSize} souls a tier step, "
                              + $"{PerHour} an hour ({(kind == RiteKind.Feeding ? raiser?.Name?.ToString() : "the path of Ascension")}), {Hours:0} hour(s).");
            }

            public bool IsEmpty => Batches.Count == 0;

            public float ProgressAt(int elapsedHours) => Math.Min(1f, elapsedHours / Hours);

            public void SacrificeUpTo(float progress, Hero raiser)
            {
                var party = MobileParty.MainParty;
                if (party == null) return;
                int due = progress >= 1f ? Batches.Count : Math.Min(Batches.Count, (int)Math.Ceiling(Batches.Count * progress));
                var thisHour = TroopRoster.CreateDummyTroopRoster();
                int killedBefore = Killed;
                while (Next < due)
                {
                    if (party.MemberRoster.TotalManCount >= party.Party.PartySizeLimit)
                    {
                        if (!_fullSaid) InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_rite_full"), Colors.Magenta));
                        _fullSaid = true;
                        PartyFull = true;
                        break;
                    }
                    Batch batch = Batches[Next];
                    Next++;
                    CharacterObject spirit = TakeBatch(batch);
                    if (spirit == null) continue;
                    party.MemberRoster.AddToCounts(spirit, 1);
                    thisHour.AddToCounts(spirit, 1);
                    Risen.AddToCounts(spirit, 1);
                    Killed += batch.Count;
                }
                CountForThePaths(Killed - killedBefore);
                if (thisHour.TotalManCount <= 0) return;
                var line = SotorText.GetObject(Kind == RiteKind.Feeding ? "sotor_feed_rising" : "sotor_rite_rising");
                line.SetTextVariable("RESULT", Describe(thisHour));
                InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
                var settlement = Settlement.CurrentSettlement;
                if (settlement == null) return;
                foreach (TroopRosterElement e in thisHour.GetTroopRoster())
                {
                    if (e.Character == null || e.Number <= 0) continue;
                    try
                    {
                        using (SotorGraveyardRecruitTextPatch.Scope(e.Character.Name))
                            CampaignEventDispatcher.Instance.OnTroopRecruited(raiser ?? Hero.MainHero, settlement, null, e.Character, e.Number);
                    }
                    catch (Exception ex)
                    {
                        SotorLog.Warn($"Dark rite: the +N bubble failed ({ex.GetType().Name}): {ex.Message}");
                    }
                }
            }

            private void CountForThePaths(int killed)
            {
                if (killed <= 0) return;
                try
                {
                    if (Kind == RiteKind.Feeding) SotorMythicHooks.OnFed(killed);
                    else SotorMythicHooks.OnPrisonersSacrificed(killed);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Dark rite: counting for the mythic paths failed ({ex.GetType().Name}): {ex.Message}");
                }
            }

            public void Finish(string why)
            {
                int spared = Math.Max(0, Offered - Killed);
                SotorLog.Info($"Dark rite ({Kind}) at {Where} ended ({why}): {Killed} of {Offered} died, {spared} back to the cells; risen {Describe(Risen)}.");
                string line = AnswerLine(Risen, spared, Kind);
                if (!string.IsNullOrEmpty(line)) InformationManager.DisplayMessage(new InformationMessage(line, Colors.Magenta));
            }
        }

        public static int AscensionBatchesPerHour()
        {

            return SotorMythicHooks.Ask(SotorMythicHooks.AscensionBatchesPerHour, 1);
        }

        public static int BatchesPerHour(Hero raiser)
        {
            SpellCastingLevel level = raiser != null ? SotorSpellcraftHelper.GetCastingLevel(raiser) : SpellCastingLevel.None;
            return level >= SpellCastingLevel.Archmage ? 3 : level >= SpellCastingLevel.Master ? 2 : 1;
        }

        public static string AnswerLine(TroopRoster risen, int spared, RiteKind kind = RiteKind.Rite)
        {
            string line = risen == null || risen.TotalManCount <= 0
                ? SotorText.Rendered(kind == RiteKind.Feeding ? "sotor_feed_none" : "sotor_rite_none")
                : string.Empty;
            if (spared > 0)
            {
                var back = SotorText.GetObject("sotor_rite_spared");
                back.SetTextVariable("COUNT", spared);
                line = string.IsNullOrEmpty(line) ? back.ToString() : line + " " + back;
            }
            return line;
        }

        private static int TakeFromCells(TroopRoster cells, CharacterObject troop, int n)
        {
            if (cells == null || troop == null || n <= 0) return 0;
            int index = cells.FindIndexOfTroop(troop);
            if (index < 0) return 0;
            var e = cells.GetElementCopyAtIndex(index);
            int take = Math.Min(n, e.Number);
            if (take <= 0) return 0;
            int healthy = e.Number - e.WoundedNumber;
            int wounded = Math.Max(0, take - healthy);
            cells.AddToCounts(troop, -take, false, -wounded);
            return take;
        }

        private static IEnumerable<Hero> LordsInCells()
        {
            var prisoners = MobileParty.MainParty?.PrisonRoster;
            if (prisoners == null) yield break;
            float comesOfAge = Campaign.Current?.Models?.AgeModel?.HeroComesOfAge ?? 18;
            foreach (TroopRosterElement e in prisoners.GetTroopRoster())
            {
                Hero h = e.Character?.HeroObject;
                if (h == null || !h.IsAlive || !h.IsPrisoner || h.Age < comesOfAge) continue;
                yield return h;
            }
        }

        public static bool HasLord() => LordsInCells().Any();

        public static bool CanRaiseLords(Hero raiser)
            => raiser != null && SotorSpellcraftHelper.GetCastingLevel(raiser) >= SpellCastingLevel.Master;

        public static bool LordOption(TaleWorlds.CampaignSystem.GameMenus.MenuCallbackArgs args, Hero raiser)
        {

            int state = SotorMythicHooks.LordAltarState(Hero.MainHero);
            if (state == 0) return false;
            TextObject block = state == 1 ? SotorMythicHooks.FirstLordBlock(Hero.MainHero) : null;
            bool open = block == null && HasLord();
            var reason = block ?? SotorText.GetObject("sotor_rite_need_lord");
            return MenuHelper.SetOptionProperties(args, open, !open, reason);
        }

        private static bool LordsRise() => SotorMythicHooks.CanRaiseLords(Hero.MainHero);

        public static bool RiteOption(TaleWorlds.CampaignSystem.GameMenus.MenuCallbackArgs args)
        {
            if (SotorMythicHooks.CanFeed(Hero.MainHero)) return false;

            if (!SotorMythicHooks.CanHoldRites(Hero.MainHero)) return false;
            bool any = HasOffering();
            return MenuHelper.SetOptionProperties(args, any, !any, SotorText.GetObject("sotor_rite_need_prisoners"));
        }

        public static void ChooseLord(Action<Hero> onChosen)
        {
            var elements = new List<InquiryElement>();

            bool rise = LordsRise();
            foreach (Hero h in LordsInCells())
            {

                string hintText = "";
                if (rise)
                {
                    var hint = SotorText.GetObject("sotor_rite_lord_hint");
                    hint.SetTextVariable("NAME", h.Name);
                    hintText = hint.ToString();
                }
                elements.Add(new InquiryElement(h, h.Name.ToString(),
                    new CharacterImageIdentifier(CharacterCode.CreateFrom(h.CharacterObject)), true, hintText));
            }
            if (elements.Count == 0) return;
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                SotorText.Rendered("sotor_rite_lord_title"),

                SotorText.Rendered("sotor_rite_lord_text"),
                elements, true, 1, 1,
                SotorText.Rendered("sotor_str_accept"), SotorText.Rendered("sotor_str_cancel"),
                selected =>
                {
                    if (selected != null && selected.Count > 0 && selected[0]?.Identifier is Hero h) onChosen?.Invoke(h);
                },
                null));
        }

        public static void SacrificeLord(Hero lord, string where, Action afterwards)
        {
            if (lord == null || !lord.IsAlive || !lord.IsPrisoner) return;

            ExecuteLord(lord, where, afterwards);
        }

        private static void ExecuteLord(Hero lord, string where, Action afterwards)
        {
            if (lord == null || !lord.IsAlive || !lord.IsPrisoner) return;
            try
            {
                MBInformationManager.ShowSceneNotification(HeroExecutionSceneNotificationData.CreateForPlayerExecutingHero(lord, () =>
                {
                    try
                    {
                        var party = MobileParty.MainParty;
                        if (party == null || !lord.IsAlive || lord.PartyBelongedToAsPrisoner != party.Party) return;
                        string name = lord.Name.ToString();
                        if (!LordsRise())
                        {

                            bool held = SotorMythicHooks.RaiseLordHidden(lord, where);
                            if (!held && lord.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
                            {
                                KillCharacterAction.ApplyByExecution(lord, Hero.MainHero);
                            }
                            if (held || !lord.IsAlive)
                            {
                                if (held) SotorMythicHooks.NoteFirstLord(lord);
                                SotorMythicHooks.OnLordSacrificed(lord, false);
                                SotorLog.Info($"Dark rite at {where}: {name} died on the altar (the first lord{(held ? ", held for the Ancient Lich" : "")}).");
                            }
                            else
                            {
                                var refused = SotorText.GetObject("sotor_undead_refused");
                                refused.SetTextVariable("NAME", name);
                                InformationManager.DisplayMessage(new InformationMessage(refused.ToString(), Colors.Magenta));
                            }
                            afterwards?.Invoke();
                            return;
                        }

                        bool risen = lord.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed)
                                     && SotorMythicHooks.RaiseLord(lord, where);

                        if (risen) SotorMythicHooks.OnLordSacrificed(lord, true);
                        if (!risen)
                        {
                            var line = SotorText.GetObject("sotor_undead_refused");
                            line.SetTextVariable("NAME", name);
                            InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
                        }
                    }
                    catch (Exception ex)
                    {
                        SotorLog.Warn($"Dark rite: the lord's sacrifice failed ({ex.GetType().Name}): {ex.Message}");
                    }
                    afterwards?.Invoke();
                }));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dark rite: the execution scene failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
