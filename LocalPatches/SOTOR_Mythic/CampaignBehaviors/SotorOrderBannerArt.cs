using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.Tableaus.Thumbnails;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorOrderBannerArt
    {
        public const string Texture = "sotor_blood_dragon_field";

        private static readonly ConditionalWeakTable<Banner, object> Registered = new ConditionalWeakTable<Banner, object>();
        private static bool _patched;

        public static Banner Make(string code)
        {
            Banner banner;
            try
            {
                banner = new Banner(code);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Order banner: the banner code did not read ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
            Registered.Add(banner, null);
            Ensure();
            return banner;
        }

        private static void Ensure()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                var target = AccessTools.Method(typeof(BannerVisual), nameof(BannerVisual.GetTableauTextureLarge),
                    new[] { typeof(BannerDebugInfo).MakeByRefType(), typeof(Action<TaleWorlds.Engine.Texture>), typeof(bool) });
                if (target == null)
                {
                    SotorLog.Warn("Order banner: BannerVisual.GetTableauTextureLarge not found; the scene keeps the code's own icon.");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(SotorOrderBannerArt), nameof(LargePrefix)));
                SotorLog.Info("Order banner: the large tableau of a registered banner is sotor_blood_dragon_field.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Order banner: the patch failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool LargePrefix(BannerVisual __instance, Action<TaleWorlds.Engine.Texture> setAction, ref TaleWorlds.Engine.Texture __result)
        {
            try
            {
                Banner banner = __instance?.Banner;
                if (banner == null || !Registered.TryGetValue(banner, out _)) return true;
                TaleWorlds.Engine.Texture art = TaleWorlds.Engine.Texture.GetFromResource(Texture);
                if (art == null) return true;
                setAction?.Invoke(art);
                __result = art;
                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
