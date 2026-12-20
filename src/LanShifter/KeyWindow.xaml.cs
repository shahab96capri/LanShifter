using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LanShifter.Core;

namespace LanShifter
{
    /// <summary>
    /// The floating widget: a keycap with the LanShifter mark (click to fix, drag to move, right-click to open
    /// LanShifter) and the current keyboard language. It never takes focus, so typing is never interrupted.
    /// </summary>
    public partial class KeyWindow : Window
    {
        private readonly Settings _settings;
        private readonly FixService _service;
        private readonly CardWindow _card = new CardWindow();
        private readonly DispatcherTimer _languageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

        private bool _down, _dragging;
        private Native.POINT _downCursor;
        private double _downLeft, _downTop;
        private IntPtr _lastTarget;
        private KeyboardLayout _lastLayout;

        internal KeyWindow(Settings settings, FixService service)
        {
            _settings = settings;
            _service = service;
            InitializeComponent();

            Key.MouseEnter += (s, e) => Hover(true);
            Key.MouseLeave += (s, e) => Hover(false);
            Key.MouseLeftButtonDown += OnDown;
            Key.MouseMove += OnMove;
            Key.MouseLeftButtonUp += OnUp;
            Key.MouseRightButtonUp += (s, e) => { e.Handled = true; App.Instance.ShowMain(); };
            Key.LostMouseCapture += (s, e) => { if (_down) { _down = false; Press(false); } };
            Key.ToolTip = BuildTooltip();
            LangButton.Click += (s, e) => OpenLanguageMenu(Pill);
            MouseEnter += (s, e) => ApplyOpacity();
            MouseLeave += (s, e) => ApplyOpacity();

            _languageTimer.Tick += (s, e) => TrackLanguage();
            Loaded += (s, e) => { PlaceInitially(); ApplyOpacity(); TrackLanguage(); _languageTimer.Start(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) _languageTimer.Start(); else _languageTimer.Stop(); };
        }

        private static object BuildTooltip()
        {
            var panel = new StackPanel();
            var title = new TextBlock { FontSize = 12.5 };
            title.SetResourceReference(TextBlock.TextProperty, "s.FixSelectedText");
            var hint = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), Foreground = (Brush)Application.Current.FindResource("Text2") };
            hint.SetResourceReference(TextBlock.TextProperty, "s.KeyTooltipHint");
            panel.Children.Add(title);
            panel.Children.Add(hint);
            return new ToolTip { Content = panel, Placement = PlacementMode.Bottom };
        }

        /// <summary>The keycap's rectangle on screen, for placing the result card beside it.</summary>
        internal Rect KeyBounds
        {
            get
            {
                var p = Key.TranslatePoint(new Point(0, 0), this);
                return new Rect(Left + p.X, Top + p.Y, Key.ActualWidth, Key.ActualHeight);
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeNoActivate(hwnd);
            HwndSource.FromHwnd(hwnd).AddHook(WndProc);
        }

        protected override void OnClosed(EventArgs e)
        {
            _languageTimer.Stop();
            _card.Close();
            base.OnClosed(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(Native.MA_NOACTIVATE);
            }
            return IntPtr.Zero;
        }

        // ------------------------------------------------------------ look

        /// <summary>Transparent as the person chose while the mouse is away; fully opaque under the mouse.</summary>
        internal void ApplyOpacity(bool preview = false)
        {
            double target = IsMouseOver || _down ? 1.0 : _settings.WidgetOpacity;
            if (preview || App.ReduceMotion)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = target;
                return;
            }
            BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(160)));
        }

        private void Hover(bool on) =>
            Sheen.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(on ? 120 : 220)));

        private void Press(bool down)
        {
            var anim = new DoubleAnimation(down ? 2.5 : 0, TimeSpan.FromMilliseconds(down ? 60 : 160))
            {
                EasingFunction = down ? null : new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut },
            };
            FaceShift.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        /// <summary>A fix landed (green) or didn't (red/blue): the ring glows once; on success the mark pops.</summary>
        private void Feedback(CardTone tone)
        {
            Ring.BorderBrush = (Brush)FindResource(tone == CardTone.Fixed ? "Success" : tone == CardTone.Problem ? "Error" : "Blue");
            var ring = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(900) };
            ring.KeyFrames.Add(new EasingDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            ring.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)), new SineEase()));
            Ring.BeginAnimation(OpacityProperty, ring);
            if (App.ReduceMotion)
                return;

            if (tone == CardTone.Fixed)
            {
                var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420)), new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }));
                MarkScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
                MarkScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
            }
            else
            {
                // A small "no" shake: nothing was changed.
                var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(320) };
                double[] xs = { -3, 3, -2, 2, -1, 0 };
                for (int i = 0; i < xs.Length; i++)
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(xs[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50 * (i + 1)))));
                FaceShift.BeginAnimation(TranslateTransform.XProperty, shake);
            }
        }

        // ------------------------------------------------------------ keyboard language

        /// <summary>Follows the keyboard language of the app being typed in (not LanShifter's own windows).</summary>
        private void TrackLanguage()
        {
            var fg = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (fg == IntPtr.Zero || pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id)
                return;
            _lastTarget = fg;
            var layout = WindowsKeyboardLayouts.ForWindow(fg, _service.Layouts);
            if (layout == null || layout == _lastLayout)
                return;
            _lastLayout = layout;
            string code = ShortCode(layout);
            LangCode.Text = code;
            _card.SetLanguage(code);
            LangButton.ToolTip = layout.DisplayName;
        }

        internal static string ShortCode(KeyboardLayout layout) =>
            string.IsNullOrEmpty(layout?.Language) ? "?" : layout.Language.ToUpperInvariant();

        /// <summary>Lists the installed keyboards; choosing one switches the app being typed in to it.</summary>
        internal void OpenLanguageMenu(UIElement anchor)
        {
            LangItems.Children.Clear();
            foreach (var layout in _service.Layouts)
            {
                var l = layout;
                var row = new DockPanel { FlowDirection = Loc.Flow };
                var check = new TextBlock
                {
                    Text = l == _lastLayout ? "\uE73E" : "",
                    Style = (Style)FindResource("Icon"),
                    FontSize = 12,
                    Width = 18,
                    Foreground = (Brush)FindResource("Cyan"),
                };
                var code = new TextBlock { Text = ShortCode(l), FontWeight = FontWeights.SemiBold, Width = 30, FontFamily = App.UiFont, Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center };
                var name = Pages.Rows.UserText(l.DisplayName, 13, (Brush)FindResource("Text2"), FontWeights.Normal);
                DockPanel.SetDock(check, Dock.Left);
                DockPanel.SetDock(code, Dock.Left);
                row.Children.Add(check);
                row.Children.Add(code);
                row.Children.Add(name);
                var button = new Button { Style = (Style)FindResource("MenuRow"), Content = row, Focusable = false };
                button.Click += (s, e) => { LangMenu.IsOpen = false; SwitchTo(l); };
                LangItems.Children.Add(button);
            }
            LangMenu.PlacementTarget = anchor;
            LangMenu.IsOpen = true;
        }

        private void SwitchTo(KeyboardLayout layout)
        {
            if (_lastTarget == IntPtr.Zero || layout.Handle == 0)
                return;
            Native.PostMessage(_lastTarget, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, new IntPtr(layout.Handle));
            _lastLayout = null; // re-read on the next tick
        }

        // ------------------------------------------------------------ mouse

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _down = true;
            _dragging = false;
            Native.GetCursorPos(out _downCursor);
            _downLeft = Left;
            _downTop = Top;
            Key.CaptureMouse();
            Press(true);
            e.Handled = true;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_down)
                return;
            Native.GetCursorPos(out var p);
            double dx = p.X - _downCursor.X, dy = p.Y - _downCursor.Y;
            if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < 5)
                return;
            if (!_dragging)
            {
                _dragging = true;
                Press(false);
                _card.HideNow();
                LangMenu.IsOpen = false;
            }
            var dpi = VisualTreeHelper.GetDpi(this);
            Left = _downLeft + dx / dpi.DpiScaleX;
            Top = _downTop + dy / dpi.DpiScaleY;
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_down)
                return;
            _down = false;
            Key.ReleaseMouseCapture();
            Press(false);
            e.Handled = true;
            if (_dragging)
            {
                KeepOnScreen();
                _settings.Left = Left;
                _settings.Top = Top;
                _settings.Save();
            }
            else
            {
                Fix();
            }
        }

        // ------------------------------------------------------------ fixing

        internal async void Fix()
        {
            // LanShifter's own window has focus: there's no text of the person's to fix there.
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
            if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id)
            {
                Report(CardTone.Info, Loc.T("SwitchToYourApp"), Loc.T("SwitchToYourAppDetail"));
                return;
            }

            FixResult result;
            try
            {
                result = await _service.FixAsync();
            }
            catch (Exception ex)
            {
                Diagnostics.Log("Fix failed: " + ex);
                Report(CardTone.Problem, Loc.T("FixFailed"), Loc.T("FixFailedDetail"));
                return;
            }

            var c = result.Conversion;
            switch (result.Outcome)
            {
                case FixOutcome.Fixed:
                    Feedback(CardTone.Fixed);
                    ShowCard(CardTone.Fixed, Loc.T("FixedOk"), Loc.F("FixedDirection", c.From?.DisplayName, c.To?.DisplayName), c.Original, c.Text);
                    App.Instance.OnFixed(c);
                    _lastLayout = null;
                    break;
                case FixOutcome.AlreadyRight:
                    Report(CardTone.Info, Loc.T("LooksRight"), Loc.T("LooksRightDetail"));
                    break;
                case FixOutcome.NothingSelected:
                    Report(CardTone.Info, Loc.T("SelectFirst"), Loc.T("SelectFirstDetail"));
                    break;
                case FixOutcome.NeedTwoKeyboards:
                    Report(CardTone.Problem, Loc.T("StatusNeedKeyboards"), Loc.T("StatusNeedKeyboardsDetail"));
                    break;
            }
        }

        private void Report(CardTone tone, string message, string detail)
        {
            Feedback(tone);
            ShowCard(tone, message, detail, null, null);
        }

        private void ShowCard(CardTone tone, string message, string detail, string before, string after, double seconds = 0)
        {
            if (!IsVisible)
            {
                // The key is hidden (shortcut only): show the card where the key would be.
                if (tone == CardTone.Fixed)
                    App.Instance.ShowTrayNote(message, (after ?? "").Length > 80 ? after.Substring(0, 79) + "…" : after);
                return;
            }
            _card.Show(KeyBounds, tone, message, detail, before, after, seconds);
        }

        internal void Greet() =>
            ShowCard(CardTone.Info, Loc.T("GreetTitle"), Loc.T("GreetDetail"), null, null, seconds: 8);

        // ------------------------------------------------------------ placement

        private void PlaceInitially()
        {
            if (_settings.Left.HasValue && _settings.Top.HasValue)
            {
                Left = _settings.Left.Value;
                Top = _settings.Top.Value;
                KeepOnScreen();
            }
            else
            {
                ResetPosition(save: false);
            }
        }

        /// <summary>Back to the bottom-right corner of the main screen.</summary>
        internal void ResetPosition(bool save = true)
        {
            UpdateLayout();
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 16;
            Top = area.Bottom - ActualHeight - 80;
            if (save)
            {
                _settings.Left = Left;
                _settings.Top = Top;
                _settings.Save();
            }
        }

        /// <summary>Keeps the key fully on the monitor it's on (or the nearest one, if that monitor is gone).</summary>
        private void KeepOnScreen()
        {
            UpdateLayout();
            var m = Shell.Margin;
            var visible = new Rect(Left + m.Left, Top + m.Top, Math.Max(1, ActualWidth - m.Left - m.Right), Math.Max(1, ActualHeight - m.Top - m.Bottom));
            var area = WidgetPlacement.WorkAreaAt(this, new Point(visible.Left + visible.Width / 2, visible.Top + visible.Height / 2));
            var p = WidgetPlacement.Clamp(visible, area);
            Left = p.X - m.Left;
            Top = p.Y - m.Top;
        }
    }
}
