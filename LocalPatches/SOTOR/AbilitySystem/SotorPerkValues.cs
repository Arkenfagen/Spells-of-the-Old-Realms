using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using SOTOR.AbilitySystem.StatusEffects;
using TaleWorlds.ModuleManager;

namespace SOTOR.AbilitySystem
{

    public static class SotorPerkValues
    {
        private const string FileName = "sotor_perk_values.xml";

        private static readonly List<KeyValuePair<string, float>> Defaults = new List<KeyValuePair<string, float>>
        {
            Pair(SelfishSelfDamageReductionId, 90f),
            Pair(SelfishDurationId, 15f),
            Pair(WellControlledFriendlyDamageReductionId, 30f),
            Pair(WellControlledSimAdvantageId, 5f),
            Pair(LibrarianSpellcraftXpId, 25f),
            Pair(LibrarianGoldDiscountId, 50f),
            Pair(StorytellerCompanionXpId, 1000f),
            Pair(StorytellerMoraleId, 5f),
            Pair(OvercasterEffectivenessId, 20f),
            Pair(OvercasterWindsCostId, 30f),
            Pair(EfficientEffectivenessId, 20f),
            Pair(EfficientWindsCostId, 30f),
            Pair(ImprovisionWindsFloorId, 25f),
            Pair(ImprovisionPersuasionId, 10f),
            Pair(CatalystWindsPerItemId, 5f),
            Pair(CatalystTownRegenId, 20f),
            Pair(DampenerOwnSpellDamageId, 15f),
            Pair(DampenerFormationSpellResistId, 30f),
            Pair(DampenerWardSaveId, 5f),
            Pair(ArcaneLinkFormationDamageId, 10f),
        };

        public const string SelfishSelfDamageReductionId = "SelfishSelfDamageReduction";
        public const string SelfishDurationId = "SelfishDuration";
        public const string WellControlledFriendlyDamageReductionId = "WellControlledFriendlyDamageReduction";
        public const string WellControlledSimAdvantageId = "WellControlledSimAdvantage";
        public const string LibrarianSpellcraftXpId = "LibrarianSpellcraftXp";
        public const string LibrarianGoldDiscountId = "LibrarianGoldDiscount";
        public const string StorytellerCompanionXpId = "StorytellerCompanionXp";
        public const string StorytellerMoraleId = "StorytellerMorale";
        public const string OvercasterEffectivenessId = "OvercasterEffectiveness";
        public const string OvercasterWindsCostId = "OvercasterWindsCost";
        public const string EfficientEffectivenessId = "EfficientEffectiveness";
        public const string EfficientWindsCostId = "EfficientWindsCost";
        public const string ImprovisionWindsFloorId = "ImprovisionWindsFloor";
        public const string ImprovisionPersuasionId = "ImprovisionPersuasion";
        public const string CatalystWindsPerItemId = "CatalystWindsPerItem";
        public const string CatalystTownRegenId = "CatalystTownRegen";
        public const string DampenerOwnSpellDamageId = "DampenerOwnSpellDamage";
        public const string DampenerFormationSpellResistId = "DampenerFormationSpellResist";
        public const string DampenerWardSaveId = "DampenerWardSave";
        public const string ArcaneLinkFormationDamageId = "ArcaneLinkFormationDamage";

        public const string DampenerWardSaveEffect = "dampener_ward_save";
        public const string DampenerFormationEffect = "dampener_formation_spellres";
        public const string ArcaneLinkFormationEffect = "arcanelink_magic_10";

        private static readonly Dictionary<string, float> _values = new Dictionary<string, float>();

        public static float SelfishSelfDamageMultiplier => 1f - Pct(SelfishSelfDamageReductionId);
        public static float SelfishDurationBonus => Pct(SelfishDurationId);
        public static float WellControlledFriendlyDamageMultiplier => 1f - Pct(WellControlledFriendlyDamageReductionId);
        public static float WellControlledSimAdvantage => Pct(WellControlledSimAdvantageId);
        public static float LibrarianXpMultiplier => 1f + Pct(LibrarianSpellcraftXpId);
        public static float LibrarianGoldMultiplier => 1f - Pct(LibrarianGoldDiscountId);
        public static float StorytellerCompanionXp => Get(StorytellerCompanionXpId);
        public static float StorytellerMorale => Get(StorytellerMoraleId);
        public static float OvercasterEffectiveness => Pct(OvercasterEffectivenessId);
        public static float OvercasterWindsCost => Pct(OvercasterWindsCostId);
        public static float EfficientEffectiveness => Pct(EfficientEffectivenessId);
        public static float EfficientWindsCost => Pct(EfficientWindsCostId);
        public static float ImprovisionWindsFloor => Get(ImprovisionWindsFloorId);
        public static float ImprovisionPersuasion => Pct(ImprovisionPersuasionId);
        public static float CatalystWindsPerItem => Get(CatalystWindsPerItemId);
        public static float CatalystTownRegenMultiplier => 1f + Pct(CatalystTownRegenId);
        public static float DampenerOwnSpellDamage => Pct(DampenerOwnSpellDamageId);

        public static float Get(string id)
        {
            if (id != null && _values.TryGetValue(id, out var v)) return v;
            foreach (var d in Defaults)
            {
                if (d.Key == id) return d.Value;
            }
            return 0f;
        }

        public static string Text(string id) => Get(id).ToString("0.##", CultureInfo.InvariantCulture);

        private static float Pct(string id) => Get(id) / 100f;

        private static KeyValuePair<string, float> Pair(string id, float value) => new KeyValuePair<string, float>(id, value);

        public static void Reload()
        {
            _values.Clear();
            var path = FilePath();
            if (path == null)
            {
                SotorLog.Warn("SotorPerkValues: could not resolve module path; using default perk values.");
                ApplyStatusEffects();
                return;
            }

            try
            {
                if (!File.Exists(path))
                {
                    WriteDefaultFile(path);
                    SotorLog.Info($"SotorPerkValues: no perk file; wrote defaults to {path}.");
                }

                var doc = new XmlDocument();
                doc.Load(path);

                int read = 0;
                foreach (XmlNode node in doc.SelectNodes("//PerkValues/Value"))
                {
                    var id = node?.Attributes?["id"]?.Value;
                    var raw = node?.Attributes?["value"]?.Value;
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!IsKnown(id))
                    {
                        SotorLog.Warn($"SotorPerkValues: unknown id '{id}' in {FileName}; ignored.");
                        continue;
                    }
                    if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                    {
                        SotorLog.Warn($"SotorPerkValues: '{id}' value '{raw}' is not a number; keeping the default {Text(id)}.");
                        continue;
                    }
                    _values[id] = v;
                    read++;
                }

                SotorLog.Info($"SotorPerkValues loaded: {read} value(s) from {FileName}. " + Summary());
            }
            catch (System.Exception ex)
            {

                _values.Clear();
                SotorLog.Warn($"SotorPerkValues: {FileName} could not be read, so ALL perk values use their defaults. "
                              + $"{ex.GetType().Name}: {ex.Message}");
            }

            ApplyStatusEffects();
        }

        private static bool IsKnown(string id)
        {
            foreach (var d in Defaults)
            {
                if (d.Key == id) return true;
            }
            return false;
        }

        private static string Summary()
        {
            var changed = new List<string>();
            foreach (var d in Defaults)
            {
                float v = Get(d.Key);
                if (System.Math.Abs(v - d.Value) > 0.0001f) changed.Add($"{d.Key}={Text(d.Key)} (default {d.Value})");
            }
            return changed.Count == 0 ? "All at defaults." : "Changed: " + string.Join(", ", changed) + ".";
        }

        private static void ApplyStatusEffects()
        {
            SetTemplateValue(DampenerWardSaveEffect, Pct(DampenerWardSaveId));
            SetTemplateValue(DampenerFormationEffect, Pct(DampenerFormationSpellResistId));
            SetTemplateValue(ArcaneLinkFormationEffect, Pct(ArcaneLinkFormationDamageId));
        }

        private static void SetTemplateValue(string effectId, float value)
        {
            var template = StatusEffectManager.GetTemplate(effectId);
            if (template == null)
            {
                SotorLog.Warn($"SotorPerkValues: status effect '{effectId}' not loaded; its perk value cannot apply.");
                return;
            }
            template.BaseEffectValue = value;
        }

        private static string FilePath()
        {
            try
            {
                return Path.Combine(ModuleHelper.GetModuleFullPath("SOTOR"), "ModuleData", FileName);
            }
            catch
            {
                return null;
            }
        }

        private static void WriteDefaultFile(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                sb.AppendLine("<!--");
                sb.AppendLine("  SOTOR perk values. Change any number, save, and load your campaign. No restart needed.");
                sb.AppendLine("  Numbers are in the same units the perk text uses: 20 means 20%, 5 means +5 Winds.");
                sb.AppendLine("  The perk descriptions in game update to match what you set here.");
                sb.AppendLine("  A value that is missing or not a number keeps its default. Delete this file to get");
                sb.AppendLine("  a fresh copy with the defaults. The log at Documents/Mount and Blade II Bannerlord/");
                sb.AppendLine("  Logs/SOTOR/latest.txt lists every value you changed.");
                sb.AppendLine("-->");
                sb.AppendLine("<PerkValues>");
                Group(sb, "Selfish (Spellcraft 50)");
                Line(sb, SelfishSelfDamageReductionId, "% less damage your own spells do to you");
                Line(sb, SelfishDurationId, "% longer spell durations");
                Group(sb, "Well Controlled (Spellcraft 50)");
                Line(sb, WellControlledFriendlyDamageReductionId, "% less damage your spells do to your own troops");
                Line(sb, WellControlledSimAdvantageId, "% advantage in simulated battles");
                Group(sb, "Librarian (Spellcraft 125)");
                Line(sb, LibrarianSpellcraftXpId, "% more Spellcraft experience from casting");
                Line(sb, LibrarianGoldDiscountId, "% less gold to learn spells and lores");
                Group(sb, "Storyteller (Spellcraft 125)");
                Line(sb, StorytellerCompanionXpId, "experience per day for each companion, in a random skill");
                Line(sb, StorytellerMoraleId, "party morale");
                Group(sb, "Overcaster (Spellcraft 150)");
                Line(sb, OvercasterEffectivenessId, "% more effective spells");
                Line(sb, OvercasterWindsCostId, "% more Winds of Magic per spell");
                Group(sb, "Efficient Spellcaster (Spellcraft 150)");
                Line(sb, EfficientEffectivenessId, "% less effective spells");
                Line(sb, EfficientWindsCostId, "% less Winds of Magic per spell");
                Group(sb, "Improvision (Spellcraft 225)");
                Line(sb, ImprovisionWindsFloorId, "Winds of Magic you start a battle with at least");
                Line(sb, ImprovisionPersuasionId, "% better persuasion chance");
                Group(sb, "Catalyst (Spellcraft 225)");
                Line(sb, CatalystWindsPerItemId, "extra Winds at battle start per enchanted item worn");
                Line(sb, CatalystTownRegenId, "% faster Winds regeneration while waiting in a town");
                Group(sb, "Dampener (Spellcraft 250)");
                Line(sb, DampenerOwnSpellDamageId, "% less damage from your own damaging spells");
                Line(sb, DampenerFormationSpellResistId, "% less spell damage taken by troops in your formation");
                Line(sb, DampenerWardSaveId, "% ward save");
                Group(sb, "Arcane Link (Spellcraft 250)");
                Line(sb, ArcaneLinkFormationDamageId, "% more damage for troops in the formation you captain");
                sb.AppendLine("</PerkValues>");
                File.WriteAllText(path, sb.ToString());
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"SotorPerkValues: could not write default file: {ex.Message}");
            }
        }

        private static void Group(System.Text.StringBuilder sb, string title)
        {
            sb.AppendLine();
            sb.AppendLine($"  <!-- {title} -->");
        }

        private static void Line(System.Text.StringBuilder sb, string id, string meaning)
        {
            string def = Defaults.Find(d => d.Key == id).Value.ToString("0.##", CultureInfo.InvariantCulture);
            sb.AppendLine($"  <Value id=\"{id}\" value=\"{def}\" />   <!-- {meaning} -->");
        }
    }
}
