using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorLessonPopup
    {
        private static LessonLayer _layer;
        private static SotorLessonVM _dataSource;

        public static void Open(SkillObject skill, int have, int start, Action<int> onAccept, string askId = null, string countId = null)
        {
            if (_layer != null || skill == null || have <= 0) return;
            var screen = ScreenManager.TopScreen;
            if (screen == null) return;

            _dataSource = new SotorLessonVM(skill, have, start, n =>
            {
                Close();
                onAccept?.Invoke(n);
            }, Close, askId, countId);
            _layer = new LessonLayer(Close);
            _layer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
            _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericCampaignPanelsGameKeyCategory"));
            _layer.LoadMovie("SotorLesson", _dataSource);
            _layer.IsFocusLayer = true;
            screen.AddLayer(_layer);
            ScreenManager.TrySetFocus(_layer);
        }

        public static void Close()
        {
            if (_layer == null) return;
            var layer = _layer;
            _layer = null;
            layer.IsFocusLayer = false;
            ScreenManager.TryLoseFocus(layer);
            ScreenManager.TopScreen?.RemoveLayer(layer);
            _dataSource?.OnFinalize();
            _dataSource = null;
        }

        private class LessonLayer : GauntletLayer
        {
            private readonly Action _onExit;

            public LessonLayer(Action onExit)
                : base("SotorLesson", 1000, shouldClear: false)
            {
                _onExit = onExit;
            }

            protected override void Tick(float dt)
            {
                base.Tick(dt);
                if (Input.IsHotKeyReleased("Exit") || Input.IsKeyReleased(InputKey.Escape))
                {
                    _onExit?.Invoke();
                }
            }
        }
    }

    public class SotorLessonVM : ViewModel
    {
        private readonly SkillObject _skill;
        private readonly Action<int> _onAccept;
        private readonly Action _onCancel;
        private int _scrolls;
        private string _countText;
        private string _previewText;

        private readonly string _countId;

        public SotorLessonVM(SkillObject skill, int have, int start, Action<int> onAccept, Action onCancel, string askId = null, string countId = null)
        {
            _countId = countId;
            _skill = skill;
            _onAccept = onAccept;
            _onCancel = onCancel;
            MaxScrolls = Math.Max(1, have);
            var title = SotorText.GetObject("sotor_myth_lich_teach_ask_title");
            title.SetTextVariable("SKILL", skill.Name);
            TitleText = title.ToString();
            var text = SotorText.GetObject(askId ?? "sotor_myth_lich_teach_ask");
            text.SetTextVariable("HAVE", have);
            DescriptionText = text.ToString();
            AcceptText = SotorText.Rendered("sotor_str_accept");
            CancelText = GameTexts.FindText("str_cancel").ToString();
            Scrolls = Math.Max(1, Math.Min(start, MaxScrolls));
            Refresh();
        }

        [DataSourceProperty] public string TitleText { get; }
        [DataSourceProperty] public string DescriptionText { get; }
        [DataSourceProperty] public string AcceptText { get; }
        [DataSourceProperty] public string CancelText { get; }
        [DataSourceProperty] public int MinScrolls => 1;
        [DataSourceProperty] public int MaxScrolls { get; }

        [DataSourceProperty]
        public int Scrolls
        {
            get => _scrolls;
            set
            {
                int v = Math.Max(1, Math.Min(value, MaxScrolls));
                if (v == _scrolls) return;
                _scrolls = v;
                OnPropertyChangedWithValue(v, nameof(Scrolls));
                Refresh();
            }
        }

        [DataSourceProperty]
        public string CountText
        {
            get => _countText;
            set
            {
                if (value == _countText) return;
                _countText = value;
                OnPropertyChangedWithValue(value, nameof(CountText));
            }
        }

        [DataSourceProperty]
        public string PreviewText
        {
            get => _previewText;
            set
            {
                if (value == _previewText) return;
                _previewText = value;
                OnPropertyChangedWithValue(value, nameof(PreviewText));
            }
        }

        private void Refresh()
        {
            try
            {
                var count = SotorText.GetObject(_countId ?? "sotor_myth_lich_teach_count");
                count.SetTextVariable("COUNT", _scrolls);
                count.SetTextVariable("HAVE", MaxScrolls);
                CountText = count.ToString();
                SotorLichTeaching.Forecast(Hero.MainHero, _skill, _scrolls, out int xp, out _, out _);
                var preview = SotorText.GetObject("sotor_myth_lich_teach_preview");
                preview.SetTextVariable("XP", xp.ToString("N0"));
                PreviewText = preview.ToString();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lesson slider: the preview failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public void ExecuteAccept() => _onAccept?.Invoke(_scrolls);

        public void ExecuteCancel() => _onCancel?.Invoke();
    }
}
