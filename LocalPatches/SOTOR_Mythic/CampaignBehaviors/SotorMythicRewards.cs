using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using SOTOR.Items;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMythicRewards
    {
        public const string KRitesCheaper = "reward_rites";
        public const string KSanctumTithe = "reward_tithe";

        public const string TitheTroopId = "sotor_skeleton_swordsman";
        public const string KSanctumDead = "sanctum_dead";

        public static void OnStageSignedOff(SotorPath path, int stage)
        {
            var b = SotorMythicPathBehavior.Current;
            if (b == null) return;
            try
            {
                if (path == SotorPath.Lich) Lich(b, stage);
                else if (path == SotorPath.Vampire) Say("sotor_myth_reward_blood");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic rewards: stage {stage} of {path} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Lich(SotorMythicPathBehavior b, int stage)
        {
            switch (stage)
            {
                case SotorMythicPathBehavior.LichSouls:

                    b.SetFlag(KRitesCheaper, true);
                    break;
                case SotorMythicPathBehavior.LichLords:

                    bool barrows = SotorRestlessCryptBehavior.BarrowCount > 0;
                    int shown = RevealBarrows(!barrows);
                    Say(barrows ? "sotor_myth_reward_barrows" : "sotor_myth_reward_hideouts");
                    SotorLog.Info($"Mythic rewards: {shown} {(barrows ? "barrow(s)" : "bandit hideout(s)")} revealed on the map.");

                    var his = SotorServant.HisBarrow();
                    if (his != null)
                    {
                        SotorGameCompat.SpotHideout(his);
                        his.IsVisible = true;
                        Quests.SotorMythicQuest.Active(SotorPath.Lich)?.TrackOnlyHideout(his);
                    }
                    else TrackNearestBarrow(barrows);
                    break;
                case SotorMythicPathBehavior.LichTomes:
                    GiveFormula();
                    break;
                case SotorMythicPathBehavior.LichSanctum:

                    b.SetFlag(KSanctumTithe, true);
                    break;
            }
        }

        private static void TrackNearestBarrow(bool barrows)
        {
            try
            {
                var party = MobileParty.MainParty;
                if (party == null) return;
                Settlement best = null;
                float bestDistance = float.MaxValue;
                foreach (Settlement s in Settlement.All)
                {
                    if (s?.Hideout == null) continue;
                    if (barrows ? !SotorRestlessCryptBehavior.IsCrypt(s) : !s.Hideout.IsInfested) continue;
                    float d = s.Position.Distance(party.Position);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = s;
                    }
                }
                if (best != null) Quests.SotorMythicQuest.Active(SotorPath.Lich)?.Track(best);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic rewards: marking the nearest barrow failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static int RevealBarrows(bool banditHideouts)
        {
            int n = 0;
            foreach (Settlement s in Settlement.All)
            {
                if (s?.Hideout == null) continue;
                if (banditHideouts ? !s.Hideout.IsInfested : !SotorRestlessCryptBehavior.IsCrypt(s)) continue;
                if (!SotorGameCompat.IsHideoutSpotted(s))
                {
                    SotorGameCompat.SpotHideout(s);
                    n++;
                }
            }
            return n;
        }

        private static void GiveFormula()
        {
            Hero main = Hero.MainHero;
            var info = main?.GetExtendedInfo();
            if (info == null) return;

            var unknown = SotorItemTraitManager.CraftableTraits.Where(t => t != null && !string.IsNullOrEmpty(t.ItemTraitStringId)
                                                                    && !info.HasBlueprint(t.ItemTraitStringId)).ToList();
            var necro = unknown.Where(t => t.RequiredLore == SotorLores.LoreOfNecromancy).ToList();
            var pool = necro.Count > 0 ? necro : unknown;
            if (pool.Count == 0)
            {
                Say("sotor_myth_reward_formula_none");
                return;
            }
            var pick = pool[MBRandom.RandomInt(pool.Count)];
            info.AddBlueprint(pick.ItemTraitStringId);
            var line = SotorText.GetObject("sotor_myth_reward_formula");
            line.SetTextVariable("NAME", pick.ItemTraitName);
            InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            SotorLog.Info($"Mythic rewards: the formula '{pick.ItemTraitStringId}' was given.");
        }

        private static readonly (string Id, int Count)[] Gathering = { ("sotor_skeleton_swordsman", 6), ("sotor_skeleton_spearman", 6) };
        public const int SanctumXpPerDay = 13;

        public const int SanctumXpPerDayServant = 20;
        public static int SanctumXpNow => SotorServantCompanion.Bound ? SanctumXpPerDayServant : SanctumXpPerDay;
        private const string DeadKey = "sdead:", XpKey = "sdeadxp:";

        private sealed class Kind
        {
            public int Count;
            public int Xp;
        }

        private static Dictionary<string, Kind> ReadDead(SotorMythicPathBehavior b)
        {
            var dead = new Dictionary<string, Kind>();
            foreach (var kv in b.CountersStartingWith(DeadKey))
            {
                if (kv.Value <= 0) continue;
                string id = kv.Key.Substring(DeadKey.Length);
                dead[id] = new Kind { Count = kv.Value, Xp = Math.Max(0, b.Get(XpKey + id)) };
            }

            int old = b.Get(KSanctumDead);
            if (old > 0)
            {
                if (!dead.TryGetValue(TitheTroopId, out Kind k)) dead[TitheTroopId] = k = new Kind();
                k.Count += old;
            }
            return dead;
        }

        private static void WriteDead(SotorMythicPathBehavior b, Dictionary<string, Kind> dead)
        {
            foreach (var kv in b.CountersStartingWith(DeadKey)) b.RemoveCounter(kv.Key);
            foreach (var kv in b.CountersStartingWith(XpKey)) b.RemoveCounter(kv.Key);
            b.RemoveCounter(KSanctumDead);
            foreach (var kv in dead)
            {
                if (kv.Value.Count <= 0) continue;
                b.SetValue(DeadKey + kv.Key, kv.Value.Count);
                if (kv.Value.Xp > 0) b.SetValue(XpKey + kv.Key, kv.Value.Xp);
            }
        }

        private static int Total(Dictionary<string, Kind> dead)
        {
            int n = 0;
            foreach (var k in dead.Values) n += k.Count;
            return n;
        }

        public static int SanctumDeadNow()
        {
            var b = SotorMythicPathBehavior.Current;
            return b == null ? 0 : Total(ReadDead(b));
        }

        public static int DaysToGather()
        {
            try
            {
                var start = Campaign.Current?.Models?.CampaignTimeModel?.CampaignStartTime;
                if (!start.HasValue) return 7;
                int days = (int)start.Value.ElapsedDaysUntilNow % CampaignTime.DaysInWeek;
                return Math.Max(1, CampaignTime.DaysInWeek - days);
            }
            catch
            {
                return 7;
            }
        }

        private static bool Running(out SotorMythicPathBehavior b)
        {
            b = SotorMythicPathBehavior.Current;
            return b != null && b.Get(KSanctumTithe) > 0 && SotorMythicPathBehavior.OnLichPath(Hero.MainHero)
                   && !string.IsNullOrEmpty(b.SanctumId);
        }

        public static void GatherSanctumDead()
        {
            try
            {
                if (!Running(out var b)) return;
                var dead = ReadDead(b);
                int have = Total(dead);
                int n = 0;
                foreach (var g in Gathering)
                {
                    if (!dead.TryGetValue(g.Id, out Kind k)) dead[g.Id] = k = new Kind();
                    k.Count += g.Count;
                    n += g.Count;
                }
                WriteDead(b, dead);
                SotorLog.Info($"Mythic rewards: {n} more dead gather in the Sanctum ({have + n} there now).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic rewards: the Sanctum's gathering failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void TrainSanctumDead()
        {
            try
            {
                if (!Running(out var b)) return;
                PartyBase party = MobileParty.MainParty?.Party;
                Hero me = Hero.MainHero;
                if (party == null || me == null) return;
                var dead = ReadDead(b);
                if (dead.Count == 0) return;
                var risen = new List<string>();
                int xpPerDay = SanctumXpNow;
                foreach (string id in new List<string>(dead.Keys))
                {
                    Kind k = dead[id];
                    var troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                    if (troop == null || k.Count <= 0 || troop.UpgradeTargets == null || troop.UpgradeTargets.Length == 0) continue;
                    k.Xp += xpPerDay * k.Count;

                    var ready = new List<int>();
                    for (int i = 0; i < troop.UpgradeTargets.Length; i++)
                    {
                        if (troop.UpgradeTargets[i] != null && CanUpgrade(troop, i, k, party, me) > 0) ready.Add(i);
                    }
                    if (ready.Count == 0) continue;
                    int pick = ready[MBRandom.RandomInt(ready.Count)];
                    int n = CanUpgrade(troop, pick, k, party, me);
                    CharacterObject to = troop.UpgradeTargets[pick];
                    int xpCost = troop.GetUpgradeXpCost(party, pick);
                    k.Count -= n;
                    k.Xp = k.Count > 0 ? Math.Max(0, k.Xp - n * xpCost) : 0;
                    if (!dead.TryGetValue(to.StringId, out Kind into)) dead[to.StringId] = into = new Kind();
                    into.Count += n;
                    risen.Add($"{n}x {id} -> {to.StringId}");
                }
                WriteDead(b, dead);
                if (risen.Count > 0)
                    SotorLog.Info($"Mythic rewards: the Sanctum's dead grew stronger: {string.Join(", ", risen)} (free).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic rewards: the Sanctum's training failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static int CanUpgrade(CharacterObject troop, int branch, Kind k, PartyBase party, Hero me)
        {
            int n = k.Count;
            int xpCost = troop.GetUpgradeXpCost(party, branch);
            if (xpCost > 0) n = Math.Min(n, k.Xp / xpCost);
            return Math.Max(0, n);
        }

        public static bool SanctumDeadOpen => Running(out _);

        private static bool IsUndeadTroop(CharacterObject c) => c != null && !c.IsHero && SkeletonUpkeep.IsSkeletonChar(c);

        public static void OpenSanctumDead()
        {
            try
            {
                if (!Running(out var b)) return;
                var party = MobileParty.MainParty;
                if (party == null || Game.Current?.GameStateManager == null) return;
                var stored = ReadDead(b);
                var dead = TroopRoster.CreateDummyTroopRoster();
                foreach (var kv in stored)
                {
                    var troop = MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key);
                    if (troop == null || kv.Value.Count <= 0) continue;
                    dead.AddToCounts(troop, kv.Value.Count, false, 0, kv.Value.Xp);
                }
                int had = dead.TotalManCount;
                int before = party.MemberRoster.TotalManCount;
                var state = Game.Current.GameStateManager.CreateState<TaleWorlds.CampaignSystem.GameState.PartyState>();
                state.IsDonating = false;
                state.PartyScreenMode = PartyScreenHelper.PartyScreenMode.Normal;
                var logic = new PartyScreenLogic();
                var data = PartyScreenLogicInitializationData.CreateBasicInitDataWithMainParty(
                    dead, TroopRoster.CreateDummyTroopRoster(),
                    PartyScreenLogic.TransferState.Transferable, PartyScreenLogic.TransferState.NotTransferable,
                    PartyScreenLogic.TransferState.NotTransferable,
                    (character, type, side, leftOwner) => type == PartyScreenLogic.TroopType.Member && IsUndeadTroop(character),
                    PartyScreenHelper.PartyScreenMode.Normal,
                    leftPartyName: SotorText.GetObject("sotor_sanctum_dead_left"),
                    partyPresentationDoneButtonDelegate: (leftMembers, leftPrisoners, rightMembers, rightPrisoners, taken, released, isForced, leftParty, rightParty) =>
                    {
                        var kept = new Dictionary<string, Kind>();
                        for (int i = 0; i < leftMembers.Count; i++)
                        {
                            TroopRosterElement e = leftMembers.GetElementCopyAtIndex(i);
                            if (!IsUndeadTroop(e.Character) || e.Number <= 0) continue;
                            if (!kept.TryGetValue(e.Character.StringId, out Kind k)) kept[e.Character.StringId] = k = new Kind();
                            k.Count += e.Number;
                            k.Xp += Math.Max(0, leftMembers.GetElementXp(i));
                        }
                        WriteDead(b, kept);
                        SotorLog.Info($"Mythic rewards: the Sanctum's dead called up: {had} there before, {Total(kept)} now.");
                        return true;
                    },

                    partyPresentationDoneButtonConditionDelegate: (leftMembers, leftPrisoners, rightMembers, rightPrisoners, leftLimit, rightLimit) =>
                    {
                        int men = rightMembers.TotalManCount;
                        if (men > party.Party.PartySizeLimit && men > before)
                            return new Tuple<bool, TaleWorlds.Localization.TextObject>(false, GameTexts.FindText("str_recruit_party_size_limit"));
                        return new Tuple<bool, TaleWorlds.Localization.TextObject>(true, null);
                    },
                    isTroopUpgradesDisabled: true);
                logic.Initialize(data);
                state.PartyScreenLogic = logic;
                Game.Current.GameStateManager.PushState(state);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic rewards: the Sanctum's dead screen failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Say(string id)
        {
            InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered(id), Colors.Magenta));
        }
    }
}
