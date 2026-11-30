using System;
using System.Collections.Generic;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public static class SotorCourtRecordPopup
    {
        public const string OpenSound = "event:/ui/encounter/fief";
        private static readonly string[] Sprites = { "ui_map_incidents", "ui_town_management" };

        private static RecordLayer _layer;
        private static SotorCourtRecordVM _dataSource;
        private static readonly List<TaleWorlds.TwoDimension.SpriteCategory> _loaded = new List<TaleWorlds.TwoDimension.SpriteCategory>();

        public static bool IsOpen => _layer != null;

        public static bool Open(string title, string text, IList<(string Name, string Note)> pieces, string back, string take, string backButton,
            string none, Action<int> onPick, Action onBack)
        {
            if (_layer != null) return false;
            var screen = ScreenManager.TopScreen;
            if (screen == null) return false;
            try
            {
                LoadSprites();
                _dataSource = new SotorCourtRecordVM(title, text, pieces, back, take, backButton, none, k =>
                {
                    Close();
                    onPick?.Invoke(k);
                }, () =>
                {
                    Close();
                    onBack?.Invoke();
                });
                _layer = new RecordLayer();
                _layer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
                _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
                _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericCampaignPanelsGameKeyCategory"));
                _layer.LoadMovie("SotorCourtRecord", _dataSource);
                _layer.IsFocusLayer = true;
                screen.AddLayer(_layer);
                ScreenManager.TrySetFocus(_layer);
                try { SoundEvent.PlaySound2D(OpenSound); }
                catch (Exception ex) { SotorLog.Warn($"Court record: the sound {OpenSound} failed ({ex.GetType().Name}): {ex.Message}"); }
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Court record: the popup could not open ({ex.GetType().Name}): {ex.Message}");
                Close();
                return false;
            }
        }

        public static void Close()
        {
            var layer = _layer;
            _layer = null;
            if (layer != null)
            {
                try
                {
                    layer.IsFocusLayer = false;
                    ScreenManager.TryLoseFocus(layer);
                    ScreenManager.TopScreen?.RemoveLayer(layer);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Court record: the popup could not be closed cleanly ({ex.GetType().Name}): {ex.Message}");
                }
            }
            _dataSource?.OnFinalize();
            _dataSource = null;
            foreach (var c in _loaded)
                try { c.Unload(); } catch { }
            _loaded.Clear();
        }

        private static void LoadSprites()
        {
            var data = UIResourceManager.SpriteData;
            if (data?.SpriteCategories == null) return;
            foreach (string name in Sprites)
            {
                if (!data.SpriteCategories.TryGetValue(name, out var category) || category.IsLoaded) continue;
                try
                {
                    category.Load(UIResourceManager.ResourceContext, UIResourceManager.ResourceDepot);
                    _loaded.Add(category);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Court record: the sprites {name} could not be loaded ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private class RecordLayer : GauntletLayer
        {
            public RecordLayer() : base("SotorCourtRecord", 1000, shouldClear: false) { }

            protected override void Tick(float dt)
            {
                base.Tick(dt);
                var vm = _dataSource;
                if (vm == null) return;
                if (Input.IsHotKeyReleased("Exit") || Input.IsKeyReleased(InputKey.Escape)) vm.ExecuteBack();
                else if (Input.IsHotKeyReleased("Confirm") && vm.CanConfirm) vm.ExecuteConfirm();
            }
        }
    }

    public class SotorCourtRecordVM : ViewModel
    {
        public const int Rows = 5;
        private readonly Action<int> _onPick;
        private readonly Action _onBack;
        private readonly string _take, _backButton, _none;
        private readonly SotorCourtPieceVM[] _rows = new SotorCourtPieceVM[Rows];
        private SotorCourtPieceVM _selected, _focused;
        private string _confirmText, _note;
        private bool _canConfirm;

        public SotorCourtRecordVM(string title, string text, IList<(string Name, string Note)> pieces, string back, string take, string backButton,
            string none, Action<int> onPick, Action onBack)
        {
            Title = title ?? "";
            Description = text ?? "";
            _take = take ?? "";
            _backButton = backButton ?? "";
            _none = none ?? "";
            _onPick = onPick;
            _onBack = onBack;
            int n = Math.Min(pieces?.Count ?? 0, Rows - 1);
            for (int i = 0; i < Rows - 1; i++)
                _rows[i] = i < n ? new SotorCourtPieceVM(this, i, pieces[i].Name, pieces[i].Note, true) : new SotorCourtPieceVM(this, i, "", "", false);

            _hasBack = !string.IsNullOrEmpty(back);
            _rows[Rows - 1] = new SotorCourtPieceVM(this, -1, back ?? "", "", _hasBack);
            Refresh();
        }

        private readonly bool _hasBack;

        [DataSourceProperty] public string Title { get; }
        [DataSourceProperty] public string Description { get; }
        [DataSourceProperty] public SotorCourtPieceVM Option0 => _rows[0];
        [DataSourceProperty] public SotorCourtPieceVM Option1 => _rows[1];
        [DataSourceProperty] public SotorCourtPieceVM Option2 => _rows[2];
        [DataSourceProperty] public SotorCourtPieceVM Option3 => _rows[3];
        [DataSourceProperty] public SotorCourtPieceVM Option4 => _rows[4];

        [DataSourceProperty]
        public string ConfirmText
        {
            get => _confirmText;
            set { if (value != _confirmText) { _confirmText = value; OnPropertyChangedWithValue(value, nameof(ConfirmText)); } }
        }

        [DataSourceProperty]
        public bool CanConfirm
        {
            get => _canConfirm;
            set { if (value != _canConfirm) { _canConfirm = value; OnPropertyChangedWithValue(value, nameof(CanConfirm)); } }
        }

        [DataSourceProperty]
        public string Note
        {
            get => _note;
            set { if (value != _note) { _note = value; OnPropertyChangedWithValue(value, nameof(Note)); } }
        }

        internal void Select(SotorCourtPieceVM row)
        {
            if (_selected != null) _selected.IsSelected = false;
            _selected = row;
            if (_selected != null) _selected.IsSelected = true;
            Refresh();
        }

        internal void Focus(SotorCourtPieceVM row)
        {
            _focused = row;
            Refresh();
        }

        private void Refresh()
        {
            SotorCourtPieceVM shown = _focused ?? _selected;
            Note = shown != null ? shown.NoteText : _none;
            CanConfirm = _selected != null;
            ConfirmText = _selected != null && _selected.Index < 0 ? _backButton : _take;
        }

        public void ExecuteConfirm()
        {
            if (_selected == null) return;
            if (_selected.Index < 0) _onBack?.Invoke();
            else _onPick?.Invoke(_selected.Index);
        }

        public void ExecuteBack()
        {
            if (_hasBack) _onBack?.Invoke();
        }
    }

    public class SotorCourtPieceVM : ViewModel
    {
        private readonly SotorCourtRecordVM _owner;
        private bool _isSelected;

        public readonly int Index;
        internal readonly string NoteText;

        public SotorCourtPieceVM(SotorCourtRecordVM owner, int index, string name, string note, bool shown)
        {
            _owner = owner;
            Index = index;
            Name = name ?? "";
            NoteText = note ?? "";
            IsShown = shown;
        }

        [DataSourceProperty] public string Name { get; }
        [DataSourceProperty] public bool IsShown { get; }

        [DataSourceProperty]
        public bool IsSelected
        {
            get => _isSelected;
            set { if (value != _isSelected) { _isSelected = value; OnPropertyChangedWithValue(value, nameof(IsSelected)); } }
        }

        public void ExecuteSelect()
        {
            if (IsShown) _owner.Select(this);
        }

        public void ExecuteFocus()
        {
            if (IsShown) _owner.Focus(this);
        }

        public void ExecuteUnfocus() => _owner.Focus(null);
    }
}
