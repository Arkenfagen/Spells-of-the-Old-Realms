using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodKeepUpgradeLock
    {
        private const string MethodName = "CanPartyUpgradeTroopToTarget";
        private static readonly HashSet<MethodInfo> _hooked = new HashSet<MethodInfo>();

        public static bool IsLocked(CharacterObject upgradeTarget)
        {
            int rank = SotorMythicGifts.VampireTroopRank(upgradeTarget);
            if (rank == 3) return !SotorMythicPathBehavior.BloodKeepTaken;
            if (rank >= 4) return !SotorBloodPath.AtLeast(SotorBloodPath.Knighted);
            return false;
        }

        public static bool NeedsKnighthood(CharacterObject upgradeTarget) => SotorMythicGifts.VampireTroopRank(upgradeTarget) >= 4;

        public static void Ensure()
        {
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                var postfix = new HarmonyMethod(typeof(SotorBloodKeepUpgradeLock)
                    .GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic));

                MethodInfo native = AccessTools.Method(typeof(DefaultPartyTroopUpgradeModel), MethodName);
                Hook(harmony, native, postfix, "native");

                var installed = Campaign.Current?.Models?.PartyTroopUpgradeModel;
                if (installed == null || native == null) return;
                Type[] paramTypes = native.GetParameters().Select(p => p.ParameterType).ToArray();
                MethodInfo target = installed.GetType().GetMethod(MethodName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, paramTypes, null);
                if (target != null && target != native && !target.IsAbstract)
                {
                    Hook(harmony, target, postfix, installed.GetType().FullName);
                }
                HookPartyScreen(harmony);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep upgrade lock: hook failed ({ex.GetType().Name}): {ex.Message}. The vampires' top rank stays open.");
            }
        }

        private static void Hook(Harmony harmony, MethodInfo target, HarmonyMethod postfix, string what)
        {
            if (target == null)
            {
                SotorLog.Warn($"Blood Keep upgrade lock: {what} {MethodName} not found - not applied there.");
                return;
            }
            lock (_hooked)
            {
                if (!_hooked.Add(target)) return;
            }
            harmony.Patch(target, postfix: postfix);
            SotorLog.Info($"Blood Keep upgrade lock: hooked {target.DeclaringType?.FullName}.{MethodName} ({what}).");
        }

        private static void Postfix(object[] __args, ref bool __result)
        {
            try
            {
                if (!__result || __args == null || __args.Length < 3) return;
                if (!(__args[0] is PartyBase party) || party != PartyBase.MainParty) return;
                if (IsLocked(__args[2] as CharacterObject)) __result = false;
            }
            catch
            {

            }
        }

        private static void HookPartyScreen(Harmony harmony)
        {
            try
            {
                MethodInfo buttons = AccessTools.Method(typeof(TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyCharacterVM), "InitializeUpgrades");
                MethodInfo execute = AccessTools.Method(typeof(TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyVM), "ExecuteUpgrade");
                if (buttons != null && Claim(buttons))
                {
                    harmony.Patch(buttons, postfix: new HarmonyMethod(typeof(SotorBloodKeepUpgradeLock).GetMethod(nameof(LockButtons), BindingFlags.Static | BindingFlags.NonPublic)));
                    SotorLog.Info("Blood Keep upgrade lock: the party screen's upgrade buttons hooked (PartyCharacterVM.InitializeUpgrades).");
                }
                if (execute != null && Claim(execute))
                {
                    harmony.Patch(execute, prefix: new HarmonyMethod(typeof(SotorBloodKeepUpgradeLock).GetMethod(nameof(RefuseLocked), BindingFlags.Static | BindingFlags.NonPublic)));
                    SotorLog.Info("Blood Keep upgrade lock: the party screen's upgrades hooked (PartyVM.ExecuteUpgrade).");
                }
                if (buttons == null || execute == null)
                    SotorLog.Warn($"Blood Keep upgrade lock: the party screen's {(buttons == null ? "InitializeUpgrades" : "ExecuteUpgrade")} not found; the player's own upgrades are not locked.");
                HookDragonBloodFooter(harmony);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep upgrade lock: the party screen hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Claim(MethodInfo m)
        {
            lock (_hooked) return _hooked.Add(m);
        }

        private static string Why(CharacterObject target) =>
            SotorText.Rendered(NeedsKnighthood(target) ? "sotor_vp2_troopinfo_attr_knighted" : "sotor_troopinfo_attr_bloodkeep");

        private static void LockButtons(TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyCharacterVM __instance)
        {
            try
            {
                CharacterObject c = __instance?.Character;
                if (c == null || c.IsHero || c.UpgradeTargets == null || __instance.Upgrades == null) return;
                for (int i = 0; i < c.UpgradeTargets.Length && i < __instance.Upgrades.Count; i++)
                {
                    CharacterObject target = c.UpgradeTargets[i];
                    if (!IsLocked(target)) continue;

                    __instance.Upgrades[i].Refresh(0, false, true, true, true, Why(target), target.IsMariner);
                }
            }
            catch
            {

            }
        }

        private static bool RefuseLocked(TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyCharacterVM troop, int upgradeTargetType)
        {
            try
            {
                CharacterObject c = troop?.Character;
                if (c?.UpgradeTargets == null || upgradeTargetType < 0 || upgradeTargetType >= c.UpgradeTargets.Length) return true;
                CharacterObject target = c.UpgradeTargets[upgradeTargetType];
                if (!IsLocked(target)) return true;
                SotorLog.Info($"Blood Keep upgrade lock: {c.StringId} -> {target.StringId} refused in the party screen.");
                return false;
            }
            catch
            {
                return true;
            }
        }

        private const string HorseIcon = "{=!}<img src=\"StdAssets\\ItemIcons\\Mount\" extend=\"14\">";
        private static AccessTools.FieldRef<TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyTroopManagerVM,
            TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyVM> _partyVmOf;
        private static AccessTools.FieldRef<TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyTroopManagerVM,
            List<Tuple<TaleWorlds.Core.EquipmentElement, int>>> _initialUsedOf;

        private static void HookDragonBloodFooter(Harmony harmony)
        {
            try
            {
                var vm = typeof(TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyTroopManagerVM);
                MethodInfo labels = AccessTools.Method(vm, "UpdateLabels");
                if (labels == null || AccessTools.Field(vm, "_partyVM") == null || AccessTools.Field(vm, "_initialUsedUpgradeHorsesHistory") == null)
                {
                    SotorLog.Warn("Blood Keep upgrade lock: the Upgrade Troops footer (PartyTroopManagerVM.UpdateLabels) not found; Dragon Blood shows as a horse there.");
                    return;
                }
                if (!Claim(labels)) return;
                _partyVmOf = AccessTools.FieldRefAccess<TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyTroopManagerVM,
                    TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyVM>("_partyVM");
                _initialUsedOf = AccessTools.FieldRefAccess<TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyTroopManagerVM,
                    List<Tuple<TaleWorlds.Core.EquipmentElement, int>>>("_initialUsedUpgradeHorsesHistory");
                harmony.Patch(labels, postfix: new HarmonyMethod(typeof(SotorBloodKeepUpgradeLock).GetMethod(nameof(DragonBloodFooter), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info("Blood Keep upgrade lock: the Upgrade Troops footer hooked (Dragon Blood drawn with its own icon).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep upgrade lock: the Upgrade Troops footer hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool IsDragonBlood(TaleWorlds.Core.ItemObject item) =>
            item != null && (item.ItemCategory?.StringId == "sotor_dragon_blood" || item.StringId == "sotor_tradegood_dragonblood");

        private static void DragonBloodFooter(TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyTroopManagerVM __instance)
        {
            try
            {
                if (!(__instance is TaleWorlds.CampaignSystem.ViewModelCollection.Party.PartyTroopManagerPopUp.PartyUpgradeTroopVM)
                    || _partyVmOf == null || _initialUsedOf == null) return;
                var history = _partyVmOf(__instance)?.PartyScreenLogic?.CurrentData?.UsedUpgradeHorsesHistory;
                if (history == null) return;

                var used = new Dictionary<TaleWorlds.Core.ItemObject, int>();
                foreach (var t in history)
                {
                    var item = t?.Item1.Item;
                    if (item != null) used[item] = (used.TryGetValue(item, out int n) ? n : 0) + t.Item2;
                }
                var initial = _initialUsedOf(__instance);
                if (initial != null)
                    foreach (var t in initial)
                    {
                        var item = t?.Item1.Item;
                        if (item != null && used.ContainsKey(item)) used[item] -= t.Item2;
                    }
                int blood = 0, horses = 0;
                foreach (var kv in used)
                {
                    if (kv.Value <= 0) continue;
                    if (IsDragonBlood(kv.Key)) blood += kv.Value; else horses += kv.Value;
                }
                if (blood <= 0) return;
                string text = horses > 0 ? Counter(horses, HorseIcon) + " " : "";
                text += Counter(blood, "{=!}" + SOTOR.Items.SotorEnchantingIngredients.IconAsText(SOTOR.Items.SotorIngredientType.DragonBlood));
                __instance.HorseChangeText = text;
            }
            catch
            {

            }
        }

        private static string Counter(int amount, string icon)
        {
            TaleWorlds.Localization.MBTextManager.SetTextVariable("PAY_OR_GET", 0);
            TaleWorlds.Localization.MBTextManager.SetTextVariable("LABEL_ICON", icon);
            TaleWorlds.Localization.MBTextManager.SetTextVariable("TRADE_AMOUNT", amount);
            return TaleWorlds.Core.GameTexts.FindText("str_party_generic_label").ToString();
        }

        private static bool SignatureCheck(DefaultPartyTroopUpgradeModel m, PartyBase p, CharacterObject c)
            => m.CanPartyUpgradeTroopToTarget(p, c, c);
    }
}
