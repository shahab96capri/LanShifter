using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LanShifter
{
    internal enum CardTone
    {
        Fixed,
        Info,
        Problem,
    }

    /// <summary>
    /// The result card that opens beside the floating key: what was typed, what it became, and whether it
    /// worked, plus quick access to "switch keyboard" and the keyboard language. Never takes focus.
    /// </summary>
    public partial class CardWindow : Window
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer();
        private bool _loading;

        public CardWindow()
        {
            InitializeComponent();
            _timer.Tick += (s, e) => { if (!IsMouseOver) FadeOut(); };
            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeNoActivate(hwnd);
                HwndSource.FromHwnd(hwnd).AddHook(NoActivate);
            };
            MouseLeave += (s, e) => { if (IsVisible) RestartTimer(2.5); };
            CloseButton.Click += (s, e) => FadeOut();
            SettingsButton.Click += (s, e) => { HideNow(); App.Instance.ShowPanel(); };
            LangButton.Click += (s, e) => App.Instance.Key?.OpenLanguageMenu(LangButton);
            SwitchToggle.Checked += (s, e) => SetSwitch(true);
            SwitchToggle.Unchecked += (s, e) => SetSwitch(false);
        }

        private static IntPtr NoActivate(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(Native.MA_NOACTIVATE);
            }
            return IntPtr.Zero;
        }

        private void SetSwitch(bool on)
        {
            if (_loading)
                return;
            App.Instance.Settings.SwitchKeyboard = on;
            App.Instance.Settings.Save();
        }

        internal void SetLanguage(string code) => LangCode.Text = code;

        /// <summary>Shows a result. With before/after text, shows them as tiles; otherwise just the message.</summary>
        internal void Show(Rect anchor, CardTone tone, string message, string detail = null, string before = null, string after = null, double seconds = 0)
        {
            _loading = true;
            SwitchToggle.IsChecked = App.Instance.Settings.SwitchKeyboard;
            _loading = false;

            bool tiles = !string.IsNullOrEmpty(before) && !string.IsNullOrEmpty(after);
            Tiles.Visibility = tiles ? Visibility.Visible : Visibility.Collapsed;
            if (tiles)
            {
                SetUserText(Before, before, 20);
                SetUserText(After, after, 22);
            }

            StatusText.Text = message;
            SubText.Text = detail ?? "";
            SubText.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
            string brush = tone == CardTone.Fixed ? "Success" : tone == CardTone.Problem ? "Error" : "Blue";
            StatusDisc.Fill = (Brush)FindResource(brush);
            StatusGlyph.Text = tone == CardTone.Fixed ? "\uE73E" : tone == CardTone.Problem ? "\uE711" : "\uE946";

            if (!IsVisible)
            {
                Opacity = 0;
                base.Show();
            }
            UpdateLayout();
            Place(anchor);

            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            if (!App.ReduceMotion)
                Shift.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

            RestartTimer(seconds > 0 ? seconds : tiles ? Math.Min(7, 3.5 + after.Length * 0.04) : 4);
        }

        private static void SetUserText(System.Windows.Controls.TextBlock block, string text, double size)
        {
            text = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length > 60)
                text = text.Substring(0, 59) + "…";
            block.Text = text;
            block.FontFamily = Loc.FontOf(text);
            block.FlowDirection = Loc.FlowOf(text);
            // Long text gets smaller so more of it fits.
            block.FontSize = text.Length > 14 ? size - 6 : text.Length > 8 ? size - 3 : size;
            block.ToolTip = text.Length > 14 ? text : null;
        }

        /// <summary>Beside the key on whichever side has room; above it when the key sits low on the screen.</summary>
        private void Place(Rect key)
        {
            var area = WidgetPlacement.WorkAreaAt(this, key.TopLeft);
            double w = ActualWidth, h = ActualHeight;
            double left = key.Right + 4 - Body.Margin.Left;
            if (left + w - Body.Margin.Right > area.Right)
                left = key.Left - w - 4 + Body.Margin.Right;
            double top = key.Top - Body.Margin.Top;
            if (top + h - Body.Margin.Bottom > area.Bottom)
                top = key.Bottom - h + Body.Margin.Bottom;
            Left = Math.Max(area.Left - Body.Margin.Left, Math.Min(left, area.Right - w + Body.Margin.Right));
            Top = Math.Max(area.Top - Body.Margin.Top, Math.Min(top, area.Bottom - h + Body.Margin.Bottom));
        }

        private void RestartTimer(double seconds)
        {
            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(seconds);
            _timer.Start();
        }

        internal void HideNow()
        {
            _timer.Stop();
            BeginAnimation(OpacityProperty, null);
            Hide();
        }

        private void FadeOut()
        {
            _timer.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
            fade.Completed += (s, e) => { if (Opacity == 0) Hide(); };
            BeginAnimation(OpacityProperty, fade);
        }
    }
}
