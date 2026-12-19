using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LanShifter.Core;

namespace LanShifter
{
    /// <summary>Settings and the last fix. Opens from a right-click on the key or the tray icon.</summary>
    public partial class PanelWindow : Window
    {
        private readonly Settings _settings;
        private readonly FixService _service;
        private bool _loading;

        internal PanelWindow(Settings settings, FixService service)
        {
            _settings = settings;
            _service = service;
            InitializeComponent();
            FontFamily = App.UiFont;

            CloseButton.Click += (s, e) => Hide();
            Quit.Click += (s, e) => Application.Current.Shutdown();
            HideKey.Click += (s, e) => { ((App)Application.Current).SetKeyVisible(!_settings.KeyVisible); Hide(); };
            Deactivated += (s, e) => Hide();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };

            SwitchKeyboard.Checked += (s, e) => Save();
            SwitchKeyboard.Unchecked += (s, e) => Save();
            Shortcut.Checked += (s, e) => Save();
            Shortcut.Unchecked += (s, e) => Save();
            StartWithWindows.Checked += (s, e) => SetAutostart(true);
            StartWithWindows.Unchecked += (s, e) => SetAutostart(false);
        }

        internal void Open(Rect? cap)
        {
            Refresh();
            Opacity = 0;
            Show();
            UpdateLayout();
            Place(cap);
            Activate();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
            CloseButton.Focus();
        }

        private void Place(Rect? cap)
        {
            var area = SystemParameters.WorkArea;
            if (cap is Rect c)
            {
                // Beside the key, on whichever side has room, top-aligned with it.
                bool right = c.Right + ActualWidth - Body.Margin.Left <= area.Right;
                Left = right ? c.Right + 8 - Body.Margin.Left : c.Left - ActualWidth - 8 + Body.Margin.Right;
                Top = c.Top - Body.Margin.Top;
            }
            else
            {
                Left = area.Right - ActualWidth + Body.Margin.Right - 12;
                Top = area.Bottom - ActualHeight + Body.Margin.Bottom - 12;
            }
            Left = Math.Max(area.Left - Body.Margin.Left, Math.Min(Left, area.Right - ActualWidth + Body.Margin.Right));
            Top = Math.Max(area.Top - Body.Margin.Top, Math.Min(Top, area.Bottom - ActualHeight + Body.Margin.Bottom));
        }

        private void Refresh()
        {
            _loading = true;
            SwitchKeyboard.IsChecked = _settings.SwitchKeyboard;
            Shortcut.IsChecked = _settings.Shortcut;
            try { StartWithWindows.IsChecked = Settings.StartsWithWindows; }
            catch (Exception) { StartWithWindows.IsEnabled = false; }
            _loading = false;

            var key = ((App)Application.Current).Key;
            ShortcutTaken.Visibility = _settings.Shortcut && key != null && !key.HotkeyRegistered ? Visibility.Visible : Visibility.Collapsed;
            HideKey.Content = _settings.KeyVisible ? "Hide key" : "Show key";

            // Keyboards
            var layouts = _service.Layouts;
            Keyboards.Children.Clear();
            foreach (var layout in layouts.GroupBy(l => l.Language).Select(g => g.First()))
            {
                bool arabic = Keycap.IsArabicScript(layout.DisplayName);
                var label = new TextBlock
                {
                    Text = layout.DisplayName,
                    FontFamily = arabic ? App.PersianFont : App.UiFont,
                    FontSize = arabic ? 13.5 : 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource(arabic ? "Gold" : "Moon"),
                };
                Keyboards.Children.Add(new Border { Style = (Style)FindResource("KeyChip"), Child = label });
            }
            KeyboardsHint.Visibility = layouts.Select(l => l.Language).Distinct().Count() < 2 ? Visibility.Visible : Visibility.Collapsed;
            MiniCap.SetLegends(key?.Cap.LatinLegend.Text ?? "S", key?.Cap.OtherLegend.Text ?? "س");

            // Last fix
            var last = _service.Last;
            bool has = last != null;
            EmptyFix.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            Before.Visibility = After.Visibility = Direction.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (has)
            {
                SetScriptText(Before, last.Original, 12.5);
                SetScriptText(After, last.Text, 18);
                Direction.Text = $"{last.From?.DisplayName} to {last.To?.DisplayName}";
            }
        }

        private static void SetScriptText(TextBlock block, string text, double size)
        {
            text = (text ?? "").Trim();
            if (text.Length > 160)
                text = text.Substring(0, 159) + "…";
            bool arabic = Keycap.IsArabicScript(text);
            block.Text = text;
            block.FontFamily = arabic ? App.PersianFont : App.UiFont;
            block.FontSize = arabic ? size + 1 : size;
            block.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        private void Save()
        {
            if (_loading)
                return;
            _settings.SwitchKeyboard = SwitchKeyboard.IsChecked == true;
            _settings.Shortcut = Shortcut.IsChecked == true;
            _settings.Save();
            var key = ((App)Application.Current).Key;
            key?.ApplyShortcut();
            ShortcutTaken.Visibility = _settings.Shortcut && key != null && !key.HotkeyRegistered ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetAutostart(bool on)
        {
            if (_loading)
                return;
            try { Settings.StartsWithWindows = on; }
            catch (Exception) { StartWithWindows.IsEnabled = false; }
        }
    }
}
