using System;
using SOTOR.AbilitySystem.Rivals;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace SOTOR.AbilitySystem
{

    public static class SotorLearnedBanner
    {
        public static void Spell(string abilityId)
        {
            if (string.IsNullOrEmpty(abilityId)) return;
            Show("sotor_learned_spell", "SPELL", SotorUnlockBlurb.SpellTitle(abilityId), abilityId);
        }

        public static void Lore(string loreId)
        {
            if (string.IsNullOrEmpty(loreId)) return;
            Show("sotor_learned_lore", "LORE", SotorUnlockBlurb.LoreTitle(loreId), loreId);
        }

        private static void Show(string id, string variable, TextObject name, string what)
        {
            try
            {
                TextObject text = SotorText.GetObject(id);
                text.SetTextVariable(variable, name);
                MBInformationManager.AddQuickInformation(text);
                SotorLog.Info($"Learned banner: {id} {what}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Learned banner: {id} {what} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
