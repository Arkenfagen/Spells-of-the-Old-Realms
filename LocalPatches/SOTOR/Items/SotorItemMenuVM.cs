using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace SOTOR.Items
{

    public class SotorItemMenuVM : ItemMenuVM
    {
        private bool _isMagicItem;
        private MBBindingList<SotorItemTraitIconVM> _itemTraitList = new MBBindingList<SotorItemTraitIconVM>();
        private string _magicItemLabel;
        private string _itemEffectsLabel;

        [DataSourceProperty]
        public bool IsMagicItem
        {
            get => _isMagicItem;
            set { if (_isMagicItem != value) { _isMagicItem = value; OnPropertyChangedWithValue(value, "IsMagicItem"); } }
        }

        [DataSourceProperty]
        public MBBindingList<SotorItemTraitIconVM> ItemTraitList
        {
            get => _itemTraitList;
            set { if (_itemTraitList != value) { _itemTraitList = value; OnPropertyChangedWithValue(value, "ItemTraitList"); } }
        }

        [DataSourceProperty]
        public string MagicItemLabel
        {
            get => _magicItemLabel;
            set { if (_magicItemLabel != value) { _magicItemLabel = value; OnPropertyChangedWithValue(value, "MagicItemLabel"); } }
        }

        [DataSourceProperty]
        public string ItemEffectsLabel
        {
            get => _itemEffectsLabel;
            set { if (_itemEffectsLabel != value) { _itemEffectsLabel = value; OnPropertyChangedWithValue(value, "ItemEffectsLabel"); } }
        }

        private string _bookKnownLine = "";
        private bool _isBookKnown;
        private bool _isBookUnknown;

        [DataSourceProperty]
        public string BookKnownLine
        {
            get => _bookKnownLine;
            set { if (_bookKnownLine != value) { _bookKnownLine = value; OnPropertyChangedWithValue(value, "BookKnownLine"); } }
        }

        [DataSourceProperty]
        public bool IsBookKnown
        {
            get => _isBookKnown;
            set { if (_isBookKnown != value) { _isBookKnown = value; OnPropertyChangedWithValue(value, "IsBookKnown"); } }
        }

        [DataSourceProperty]
        public bool IsBookUnknown
        {
            get => _isBookUnknown;
            set { if (_isBookUnknown != value) { _isBookUnknown = value; OnPropertyChangedWithValue(value, "IsBookUnknown"); } }
        }

        public SotorItemMenuVM(Action<ItemVM, int> resetComparedItems, InventoryLogic inventoryLogic,
            Func<WeaponComponentData, ItemObject.ItemUsageSetFlags> getItemUsageSetFlags,
            Func<EquipmentIndex, SPItemVM> getEquipmentAtIndex)
            : base(resetComparedItems, inventoryLogic, getItemUsageSetFlags, getEquipmentAtIndex)
        {

            MagicItemLabel = SotorText.Rendered("sotor_inventory_magic_item");
            ItemEffectsLabel = SotorText.Rendered("sotor_inventory_item_effects");
        }

        public void SetItemExtra(SPItemVM item)
        {
            ItemTraitList.Clear();
            IsMagicItem = false;
            IsBookKnown = false;
            IsBookUnknown = false;
            BookKnownLine = "";
            var itemObject = item?.ItemRosterElement.EquipmentElement.Item;
            if (itemObject == null || !SotorExtendedItemManager.HasTraits(itemObject)) return;

            EnsureSotorSprites();

            IsMagicItem = true;

            bool isBook = SOTOR.CampaignBehaviors.SotorBlueprintBookBehavior.IsBookItemId(itemObject.StringId);
            var traits = SotorExtendedItemManager.GetTraitsOfItem(itemObject);
            foreach (var trait in traits)
            {
                ItemTraitList.Add(new SotorItemTraitIconVM(trait, showRequirement: isBook));
            }

            if (isBook)
            {
                BookKnownLine = BookKnownLineFor(traits, out bool known);
                bool any = !string.IsNullOrEmpty(BookKnownLine);
                IsBookKnown = any && known;
                IsBookUnknown = any && !known;
            }
        }

        private const int MaxKnownNames = 4;

        private static string BookKnownLineFor(List<SotorItemTrait> traits, out bool known)
        {
            known = false;
            try
            {
                var clan = TaleWorlds.CampaignSystem.Clan.PlayerClan;
                if (clan == null || traits == null || traits.Count == 0) return "";

                var names = new List<string>();
                var main = TaleWorlds.CampaignSystem.Hero.MainHero;
                if (main != null && KnowsAll(main, traits)) names.Add(SotorText.Rendered("sotor_inventory_book_you"));
                foreach (var hero in clan.Heroes)
                {
                    if (hero == null || hero == main || !hero.IsAlive) continue;
                    if (KnowsAll(hero, traits)) names.Add(hero.Name?.ToString() ?? "");
                }

                if (names.Count == 0) return SotorText.Rendered("sotor_inventory_book_unknown");

                known = true;
                string list = string.Join(", ", names.GetRange(0, Math.Min(names.Count, MaxKnownNames)));
                if (names.Count > MaxKnownNames)
                {
                    var more = SotorText.GetObject("sotor_inventory_book_more");
                    more.SetTextVariable("COUNT", names.Count - MaxKnownNames);
                    list += " " + more;
                }
                var line = SotorText.GetObject("sotor_inventory_book_known_by");
                line.SetTextVariable("NAMES", list);
                return line.ToString();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Book known-by line failed: {ex.Message}");
                return "";
            }
        }

        private static bool KnowsAll(TaleWorlds.CampaignSystem.Hero hero, List<SotorItemTrait> traits)
        {
            var info = SOTOR.Extensions.HeroExtensions.GetExtendedInfo(hero);
            if (info == null) return false;
            foreach (var trait in traits)
            {
                if (!info.HasBlueprint(trait.ItemTraitStringId)) return false;
            }
            return true;
        }

        private static bool _spritesLoaded;

        private static void EnsureSotorSprites()
        {
            if (_spritesLoaded) return;
            try
            {
                var spriteData = TaleWorlds.Engine.GauntletUI.UIResourceManager.SpriteData;
                if (spriteData?.SpriteCategories != null && spriteData.SpriteCategories.TryGetValue("ui_sotor", out var category)
                    && !category.IsLoaded)
                {
                    category.Load(TaleWorlds.Engine.GauntletUI.UIResourceManager.ResourceContext,
                        TaleWorlds.Engine.GauntletUI.UIResourceManager.ResourceDepot);
                }
                _spritesLoaded = true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"EnsureSotorSprites (inventory) failed: {ex.Message}");
            }
        }
    }

    public class SotorItemTraitIconVM : ViewModel
    {
        private string _icon;
        private HintViewModel _hint;

        [DataSourceProperty]
        public string Icon
        {
            get => _icon;
            set { if (_icon != value) { _icon = value; OnPropertyChangedWithValue(value, "Icon"); } }
        }

        [DataSourceProperty]
        public HintViewModel Hint
        {
            get => _hint;
            set { if (_hint != value) { _hint = value; OnPropertyChangedWithValue(value, "Hint"); } }
        }

        public SotorItemTraitIconVM(SotorItemTrait trait, bool showRequirement = false)
        {
            _icon = "<img src=\"" + trait.IconName + "\"/>";
            var text = SotorText.GetObject("sotor_inventory_trait_hint");
            text.SetTextVariable("NAME", trait.ItemTraitName);
            text.SetTextVariable("EFFECT", trait.ItemTraitDescription ?? "");

            string needsLine = showRequirement ? SotorSkillGate.NeedsLine(trait) : "";
            _hint = string.IsNullOrEmpty(needsLine)
                ? new HintViewModel(text)
                : new HintViewModel(new TextObject(text.ToString() + "\n" + needsLine));
        }
    }
}
