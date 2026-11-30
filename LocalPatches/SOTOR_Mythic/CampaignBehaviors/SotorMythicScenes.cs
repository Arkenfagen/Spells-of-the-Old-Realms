using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    public class SotorLichExecutionScene : SceneNotificationData
    {
        private readonly Hero _victim;
        private readonly CharacterObject _executioner;
        private readonly Action _onClose;

        public SotorLichExecutionScene(Hero victim, CharacterObject executioner, Action onClose)
        {
            _victim = victim;
            _executioner = executioner;
            _onClose = onClose;
        }

        public override string SceneID => "scn_execution_notification";

        public override TextObject TitleText => SotorText.GetObject("sotor_myth_lich_execution_title");

        public override TextObject AffirmativeText => SotorText.GetObject("sotor_myth_lich_execution_rise");

        public override bool IsAffirmativeOptionShown => true;

        public override bool IsNegativeOptionShown => false;

        public override RelevantContextType RelevantContext => RelevantContextType.Any;

        public override void OnCloseAction()
        {
            try
            {
                _onClose?.Invoke();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic scenes: the execution's close step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override SceneNotificationCharacter[] GetSceneNotificationCharacters()
        {
            Equipment victimGear = _victim.BattleEquipment.Clone(true);
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i <= EquipmentIndex.ExtraWeaponSlot; i++)
                victimGear.AddEquipmentToSlotWithoutAgent(i, default(EquipmentElement));
            ItemObject axe = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>("execution_axe");
            Equipment lichGear = (_executioner.FirstBattleEquipment ?? new Equipment()).Clone(true);
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i <= EquipmentIndex.ExtraWeaponSlot; i++)
                lichGear.AddEquipmentToSlotWithoutAgent(i, default(EquipmentElement));
            if (axe != null) lichGear.AddEquipmentToSlotWithoutAgent(EquipmentIndex.WeaponItemBeginSlot, new EquipmentElement(axe));
            return new[]
            {
                CampaignSceneNotificationHelper.CreateNotificationCharacterFromHero(_victim, victimGear),
                new SceneNotificationCharacter(_executioner, lichGear),
            };
        }
    }

    public class SotorLichDeathScene : SceneNotificationData
    {
        private readonly SceneNotificationData _native;
        private readonly Action _onClose;
        private bool _closed;

        public SotorLichDeathScene(SceneNotificationData native, Action onClose)
        {
            _native = native;
            _onClose = onClose;
        }

        public override string SceneID => _native.SceneID;
        public override TextObject TitleText => _native.TitleText;
        public override TextObject AffirmativeText => _native.AffirmativeText;
        public override bool IsAffirmativeOptionShown => _native.IsAffirmativeOptionShown;
        public override bool IsNegativeOptionShown => false;
        public override RelevantContextType RelevantContext => RelevantContextType.Any;

        public override SceneNotificationCharacter[] GetSceneNotificationCharacters() => _native.GetSceneNotificationCharacters();

        public override void OnAffirmativeAction() => Close();

        public override void OnNegativeAction() => Close();

        public override void OnCloseAction() => Close();

        private void Close()
        {
            if (_closed) return;
            _closed = true;
            try
            {
                _onClose?.Invoke();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic scenes: the death scene's close step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    public class SotorSpouseExecutionScene : SceneNotificationData
    {
        private readonly HeroExecutionSceneNotificationData _native;
        private readonly Action _onStrike;
        private readonly Action<bool> _onClose;
        private bool _struck;
        private readonly bool _spareShown;

        public SotorSpouseExecutionScene(HeroExecutionSceneNotificationData native, Action onStrike, Action<bool> onClose, bool spareShown = true)
        {
            _native = native;
            _onStrike = onStrike;
            _onClose = onClose;
            _spareShown = spareShown;
        }

        public TextObject Title { get; set; }
        public TextObject Affirmative { get; set; }

        public override string SceneID => _native.SceneID;
        public override TextObject TitleText => Title ?? _native.TitleText;
        public override TextObject AffirmativeText => Affirmative ?? _native.AffirmativeText;
        public override TextObject AffirmativeTitleText => Affirmative != null ? TextObject.GetEmpty() : _native.AffirmativeTitleText;
        public override TextObject AffirmativeDescriptionText => Affirmative != null ? TextObject.GetEmpty() : _native.AffirmativeDescriptionText;
        public override TextObject AffirmativeHintText => Affirmative != null ? TextObject.GetEmpty() : _native.AffirmativeHintText;
        public override TextObject AffirmativeHintTextExtended => Affirmative != null ? TextObject.GetEmpty() : _native.AffirmativeHintTextExtended;
        public override TextObject NegativeText => _native.NegativeText;
        public override bool IsAffirmativeOptionShown => true;
        public override bool IsNegativeOptionShown => _spareShown;
        public override RelevantContextType RelevantContext => RelevantContextType.Any;

        public override SceneNotificationCharacter[] GetSceneNotificationCharacters()
        {
            try
            {
                return SotorExecutionLook.Characters(_native.Victim, _native.Executer) ?? _native.GetSceneNotificationCharacters();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic scenes: the execution's figures failed ({ex.GetType().Name}): {ex.Message}");
                return _native.GetSceneNotificationCharacters();
            }
        }

        public override void OnAffirmativeAction()
        {
            _struck = true;
            try { _onStrike?.Invoke(); }
            catch (Exception ex) { SotorLog.Warn($"Mythic scenes: the wedding's strike failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        public override void OnNegativeAction() => Close(false);

        public override void OnCloseAction() => Close(_struck);

        private void Close(bool executed)
        {
            if (_closed) return;
            _closed = true;
            try
            {
                _onClose?.Invoke(executed);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic scenes: the wedding's execution close step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _closed;
    }
}
