using System.Collections.Generic;
using System.IO;
using System.Xml;
using TaleWorlds.ModuleManager;

namespace SOTOR.AbilitySystem
{

    public static class SotorPriceTable
    {
        private const string FileName = "sotor_spell_prices.xml";

        private static readonly Dictionary<int, int> DefaultTierCosts = new Dictionary<int, int>
        {
            [1] = 500,
            [2] = 10000,
            [3] = 25000,
            [4] = 50000,
        };

        private static readonly Dictionary<string, int> DefaultLoreCosts = SotorLores.Prices;

        private static readonly Dictionary<string, int> _spellCosts = new Dictionary<string, int>();
        private static bool _loaded;

        public static int GetSpellCost(string stringId, int spellTier)
        {
            if (!string.IsNullOrEmpty(stringId) && _spellCosts.TryGetValue(stringId, out var perSpell))
            {
                return perSpell;
            }
            return GetSpellBaseCostForTier(spellTier);
        }

        public static int GetSpellBaseCostForTier(int spellTier)
        {
            return SotorSettings.SpellTierPrices.TryGetValue(spellTier, out var slider)
                ? slider
                : DefaultTierCost(spellTier);
        }

        public static int DefaultTierCost(int spellTier)
        {
            return DefaultTierCosts.TryGetValue(spellTier, out var def) ? def : 0;
        }

        public static int GetLoreUnlockCost(string loreId)
        {
            if (loreId != null && SotorSettings.LorePrices.TryGetValue(loreId, out var slider))
            {
                return slider;
            }
            return DefaultLoreCosts.TryGetValue(loreId ?? string.Empty, out var def) ? def : 0;
        }

        private static string FilePath()
        {
            try
            {
                var modulePath = ModuleHelper.GetModuleFullPath("SOTOR");
                return Path.Combine(modulePath, "ModuleData", FileName);
            }
            catch
            {
                return null;
            }
        }

        public static void Load()
        {
            if (_loaded)
            {
                return;
            }
            _loaded = true;
            _spellCosts.Clear();

            var path = FilePath();
            if (path == null)
            {
                SotorLog.Warn("SotorPriceTable: could not resolve module path; no per-spell prices.");
                return;
            }

            try
            {
                if (!File.Exists(path))
                {
                    WriteDefaultFile(path);
                    SotorLog.Info($"SotorPriceTable: no price file; wrote the template to {path}.");
                }

                var doc = new XmlDocument();
                doc.Load(path);

                foreach (XmlNode spellNode in doc.SelectNodes("//Spells/Spell"))
                {
                    var id = spellNode?.Attributes?["id"]?.Value;
                    if (!string.IsNullOrEmpty(id) && TryReadInt(spellNode, "cost", out var cost) && cost >= 0)
                    {
                        _spellCosts[id] = cost;
                    }
                }

                bool oldTiers = doc.SelectNodes("//SpellTiers/Tier").Count > 0;
                bool oldLores = doc.SelectNodes("//LorePrices/Lore").Count > 0;
                if (oldTiers || oldLores)
                {
                    SotorLog.Warn($"SotorPriceTable: {FileName} still has "
                                  + (oldTiers && oldLores ? "<SpellTiers> and <LorePrices>" : oldTiers ? "<SpellTiers>" : "<LorePrices>")
                                  + ". Lore and spell-tier prices are now set in the mod menu (Mod Options > Learning Magic), "
                                  + "so those entries are ignored. Per-spell <Spells> entries still apply. Delete the file for a fresh template.");
                }

                SotorLog.Info($"SotorPriceTable loaded: {_spellCosts.Count} per-spell price(s).");
            }
            catch (System.Exception ex)
            {
                _spellCosts.Clear();
                SotorLog.Warn($"SotorPriceTable.Load failed ({ex.GetType().Name}): {ex.Message}; no per-spell prices.");
            }
        }

        private static bool TryReadInt(XmlNode node, string attr, out int value)
        {
            value = 0;
            var raw = node?.Attributes?[attr]?.Value;
            return !string.IsNullOrEmpty(raw) && int.TryParse(raw, out value);
        }

        private static void WriteDefaultFile(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, TemplateText());
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"SotorPriceTable: could not write the template: {ex.Message}");
            }
        }

        public static string TemplateText()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<!-- SOTOR per-spell GOLD prices.");
            sb.AppendLine();
            sb.AppendLine("     Lore prices and the price of each spell rank (Minor, Entry, Adept, Master) are set in the");
            sb.AppendLine("     mod menu: Mod Options > Spells of the Old Realms > Learning Magic.");
            sb.AppendLine();
            sb.AppendLine("     This file is only for giving ONE spell its own price. A spell listed here ignores its rank");
            sb.AppendLine("     price; every spell you don't list keeps it. The id is the spell's StringID from");
            sb.AppendLine("     ModuleData/tor_custom_xmls/tor_abilitytemplates.xml (each spell's StringID=\"...\" is the");
            sb.AppendLine("     id, and its Name=\"...\" is what you see in the spellbook). Uncomment the example below and");
            sb.AppendLine("     edit it, or add your own <Spell .../> lines. Changes apply after restarting the game. -->");
            sb.AppendLine("<SpellPrices>");
            sb.AppendLine("  <Spells>");
            sb.AppendLine("    <!-- <Spell id=\"Fireball\" cost=\"8000\" /> -->");
            sb.AppendLine("  </Spells>");
            sb.AppendLine("</SpellPrices>");
            return sb.ToString();
        }
    }
}
