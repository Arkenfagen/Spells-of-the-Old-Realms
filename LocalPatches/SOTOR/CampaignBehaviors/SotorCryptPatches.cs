using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorCryptPatches
    {
        private static bool _done;

        public static void Ensure()
        {
            if (_done) return;
            _done = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Hook(harmony, typeof(CampaignMission), "OpenHideoutBattleMission", nameof(ScenePrefix), null);
            Hook(harmony, typeof(HideoutCampaignBehavior), "game_menu_hideout_place_on_init", null, nameof(MenuPostfix));
            Hook(harmony, typeof(HideoutCampaignBehavior), "ArrangeHideoutTroopCountsForMission", nameof(ArrangePrefix), nameof(ArrangePostfix));
            HookFirstWave(harmony);
            HookSneakBoss(harmony);
        }

        private static readonly HashSet<MethodBase> _firstWaveHooked = new HashSet<MethodBase>();

        private static void HookFirstWave(Harmony harmony)
        {
            const string name = "NumberOfMaximumTroopCountForFirstFightInHideout";
            var postfix = new HarmonyMethod(typeof(SotorCryptPatches), nameof(FirstWavePostfix));
            var targets = new List<MethodInfo> { AccessTools.PropertyGetter(typeof(DefaultBanditDensityModel), name) };
            object installed = Campaign.Current?.Models?.BanditDensityModel;
            if (installed != null) targets.Add(AccessTools.PropertyGetter(installed.GetType(), name));
            foreach (MethodInfo m in targets)
            {
                if (m == null || m.IsAbstract || !_firstWaveHooked.Add(m)) continue;
                try
                {
                    harmony.Patch(m, postfix: postfix);
                    SotorLog.Info($"Barrows: hooked {m.DeclaringType?.Name}.{name}.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Barrows: could not hook {m.DeclaringType?.Name}.{name} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private static void FirstWavePostfix(ref int __result)
        {
            try
            {
                if (SotorRestlessCryptBehavior.IsBarrowFightNow) __result = SotorRestlessCryptBehavior.BarrowFirstWave;
            }
            catch
            {

            }
        }

        private static bool ArrangePrefix()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                if (s == null || !SotorRestlessCryptBehavior.IsCrypt(s)) return true;
                SotorRestlessCryptBehavior.ReserveExcess(s);
                return false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: could not size the raid ({ex.GetType().Name}): {ex.Message}; native's trim runs.");
                return true;
            }
        }

        private static int _sneakConstants;

        private static void HookSneakBoss(Harmony harmony)
        {
            Type type = AccessTools.TypeByName("SandBox.Missions.MissionLogics.Hideout.HideoutAmbushMissionController");
            if (type == null)
            {
                SotorLog.Warn("Barrows: HideoutAmbushMissionController not found - sneaking in keeps native's boss group of at most 20.");
                return;
            }
            var transpiler = new HarmonyMethod(typeof(SotorCryptPatches), nameof(SneakBossTranspiler));
            foreach (string name in new[] { "SpawnBossAndBodyguards", "SpawnRemainingTroopsForBossFight" })
            {
                foreach (MethodInfo m in AccessTools.GetDeclaredMethods(type))
                {
                    if (m.Name != name) continue;
                    try
                    {
                        int before = _sneakConstants;
                        harmony.Patch(m, transpiler: transpiler);
                        if (_sneakConstants > before) SotorLog.Info($"Barrows: sneaking in, the boss group cap in {name} is the barrow's.");
                    }
                    catch (Exception ex)
                    {
                        SotorLog.Warn($"Barrows: could not patch {name} ({ex.GetType().Name}): {ex.Message}");
                    }
                }
            }
            if (_sneakConstants == 0) SotorLog.Warn("Barrows: native's sneak-in boss cap (20) was not found - it stays 20.");
        }

        private static IEnumerable<CodeInstruction> SneakBossTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            MethodInfo cap = AccessTools.Method(typeof(SotorCryptPatches), nameof(SneakBossMax));
            for (int i = 0; i < list.Count - 1; i++)
            {
                if (list[i].opcode != OpCodes.Ldc_R4 || !(list[i].operand is float f) || f != 20f) continue;
                if (list[i + 1].opcode != OpCodes.Call || !(list[i + 1].operand is MethodInfo next) || next.Name != "Clamp") continue;
                var call = new CodeInstruction(OpCodes.Call, cap);
                call.labels.AddRange(list[i].labels);
                call.blocks.AddRange(list[i].blocks);
                list[i] = call;
                _sneakConstants++;
            }
            return list;
        }

        public static float SneakBossMax()
        {
            try
            {
                if (SotorRestlessCryptBehavior.IsBarrowFightNow) return SotorRestlessCryptBehavior.BarrowBossWave;

                float quest = SotorMythicHooks.Ask(SotorMythicHooks.SneakBossCap, 0f);
                return quest > 0f ? quest : 20f;
            }
            catch
            {
                return 20f;
            }
        }

        private static void Hook(Harmony harmony, Type type, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo original = AccessTools.Method(type, method);
                if (original == null)
                {
                    SotorLog.Warn($"Barrows: {type.Name}.{method} not found - that crypt hook is off.");
                    return;
                }
                harmony.Patch(original,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(SotorCryptPatches), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(SotorCryptPatches), postfix));
                SotorLog.Info($"Barrows: hooked {type.Name}.{method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: could not hook {type.Name}.{method} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void ScenePrefix(ref string scene)
        {
            try
            {
                Settlement s = SotorRestlessCryptBehavior.FightSettlement();
                string pick = SotorRestlessCryptBehavior.SceneFor(s);
                if (pick == null) return;
                SotorLog.Info($"Barrows: the assault on the barrow {s.StringId} uses the scene {pick} (was {scene}).");
                scene = pick;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: scene choice failed ({ex.GetType().Name}): {ex.Message}; the hideout's own scene is used.");
            }
        }

        private static void ArrangePostfix()
        {
            try
            {
                SotorRestlessCryptBehavior.EnsureNecromancerInside(Settlement.CurrentSettlement);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: could not check the Necromancer before the raid ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void MenuPostfix()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;

                if (SotorMythicHooks.IsSanctum(s))
                {
                    GameTexts.SetVariable("HIDEOUT_TEXT", SotorText.GetObject("sotor_myth_sanctum_text"));
                    return;
                }
                if (s == null || !SotorRestlessCryptBehavior.IsCrypt(s)) return;
                var description = SotorText.GetObject("sotor_crypt_description");
                GameTexts.SetVariable("HIDEOUT_DESCRIPTION", description);

                int men = 0;
                foreach (MobileParty party in s.Parties) men += party.MemberRoster.TotalManCount - party.MemberRoster.TotalWounded;
                bool hidden = s.Hideout != null && !s.Hideout.NextPossibleAttackTime.IsPast;
                if (!hidden && men > 0 && Hero.MainHero.IsWounded) return;
                var text = SotorText.GetObject(hidden ? "sotor_crypt_text_hidden" : men > 0 ? "sotor_crypt_text_guarded" : "sotor_crypt_text_empty");
                text.SetTextVariable("HIDEOUT_DESCRIPTION", description);
                GameTexts.SetVariable("HIDEOUT_TEXT", text);
            }
            catch
            {

            }
        }
    }
}
