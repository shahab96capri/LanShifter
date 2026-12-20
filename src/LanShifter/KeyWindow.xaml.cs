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
    /// The floating widget: a keycap with the LanShifter mark. Click to fix, drag to move, right-click for the
    /// settings panel. It never takes focus, so typing is never interrupted.
    /// </summary>
    public partial class KeyWindow : Window
    {
        private readonly Settings _settings;
        private readonly FixService _service;
        private readonly CardWindow _card = new CardWindow();
        private readonly DispatcherTimer _languageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        private readonly DispatcherTimer _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        private readonly DispatcherTimer _refreshSoon = new DispatcherTimer();
        private static readonly int WM_TASKBARCREATED = Native.RegisterWindowMessage("TaskbarCreated");
        private const int WM_DISPLAYCHANGE = 0x007E, WM_POWERBROADCAST = 0x0218, WM_SETTINGCHANGE = 0x001A;
        private const int PBT_APMRESUMESUSPEND = 0x7, PBT_APMRESUMEAUTOMATIC = 0x12, SPI_SETWORKAREA = 0x2F;
        private int _misses;
        private DateTime _lastRefresh = DateTime.MinValue;
        private bool _locked, _refreshing, _guarding;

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
            Key.MouseRightButtonUp += (s, e) => { e.Handled = true; _card.HideNow(); App.Instance.ShowPanel(); };
            Key.LostMouseCapture += (s, e) => { if (_down) { _down = false; Press(false); } };
            Key.ToolTip = BuildTooltip();
            MouseEnter += (s, e) => ApplyOpacity();
            MouseLeave += (s, e) => ApplyOpacity();

            _languageTimer.Tick += (s, e) => TrackLanguage();
            Loaded += (s, e) =>
            {
                PlaceInitially();
                ApplyOpacity();
                TrackLanguage();
                _languageTimer.Start();
                if (App.RenderingPreviews || _guarding)
                    return;
                _guarding = true;
                _guardTimer.Start();
                Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
                // Started with Windows, the desktop may still be settling: draw the key once more when it has.
                RefreshSoon(4);
            };
            _guardTimer.Tick += (s, e) => Guard();
            _refreshSoon.Tick += (s, e) =>
            {
                _refreshSoon.Stop();
                Refresh("after start, a display change, sign-in or wake", minGapSeconds: 10);
            };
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
            _guardTimer.Stop();
            _refreshSoon.Stop();
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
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
            // Screens changed, the PC woke up, the taskbar moved or Explorer restarted: Windows can lose an
            // always-on-top, see-through window then. Put the key back once things have settled.
            if (msg == WM_DISPLAYCHANGE || msg == WM_TASKBARCREATED
                || (msg == WM_POWERBROADCAST && (wParam.ToInt64() == PBT_APMRESUMEAUTOMATIC || wParam.ToInt64() == PBT_APMRESUMESUSPEND))
                || (msg == WM_SETTINGCHANGE && wParam.ToInt64() == SPI_SETWORKAREA))
                RefreshSoon(2);
            return IntPtr.Zero;
        }

        // ------------------------------------------------------------ staying visible

        private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            // Raised on a system thread.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                switch (e.Reason)
                {
                    case Microsoft.Win32.SessionSwitchReason.SessionLock:
                    case Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect:
                    case Microsoft.Win32.SessionSwitchReason.RemoteDisconnect:
                        _locked = true;
                        break;
                    case Microsoft.Win32.SessionSwitchReason.SessionUnlock:
                    case Microsoft.Win32.SessionSwitchReason.SessionLogon:
                    case Microsoft.Win32.SessionSwitchReason.ConsoleConnect:
                    case Microsoft.Win32.SessionSwitchReason.RemoteConnect:
                        _locked = false;
                        RefreshSoon(2);
                        break;
                }
            }));
        }

        private static readonly string[] ShellClasses =
        {
            "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "TaskSwitcherWnd",
            "ForegroundStaging", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        };

        private void RefreshSoon(double seconds)
        {
            _refreshSoon.Stop();
            _refreshSoon.Interval = TimeSpan.FromSeconds(seconds);
            _refreshSoon.Start();
        }

        /// <summary>
        /// Every two seconds: is the key really on screen? Windows sometimes stops drawing it, or lets it slip
        /// under other windows, while LanShifter thinks it's showing. Hiding and showing it again (what the person
        /// had to do by hand) fixes that, so do it for them.
        /// </summary>
        private void Guard()
        {
            if (!_settings.KeyVisible || _down || _refreshing || _locked)
                return;
            if (!IsVisible)
            {
                Refresh("hidden");
                return;
            }
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
            {
                Refresh("not shown by Windows");
                return;
            }
            if ((Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) == 0)
                Native.BringToTopmost(hwnd);

            // A full-screen video, game or slide show, or Windows' own Start menu, search or task switcher is in
            // front: the key is meant to be covered.
            var fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || Native.IsFullScreen(fg) || ShellClasses.Contains(Native.ClassOf(fg)))
            {
                _misses = 0;
                return;
            }

            // What does Windows show at the middle of the key? Our see-through window only counts where it's drawn.
            IntPtr root;
            try
            {
                var c = Key.PointToScreen(new Point(Key.ActualWidth / 2, Key.ActualHeight / 2));
                var hit = Native.WindowFromPoint(new Native.POINT { X = (int)c.X, Y = (int)c.Y });
                root = hit == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(hit, Native.GA_ROOT);
            }
            catch (InvalidOperationException)
            {
                return;
            }
            Native.GetWindowThreadProcessId(root, out uint pid);
            if (root != IntPtr.Zero && pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id)
            {
                _misses = 0;
                return;
            }

            // Something else is there. Give passing menus and tooltips a moment before acting.
            _misses++;
            if (_misses < 2)
                return;
            bool otherOnTop = root != IntPtr.Zero && (Native.GetWindowLong(root, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0;
            Native.GetWindowThreadProcessId(fg, out uint fgPid);
            if (otherOnTop && pid == fgPid)
            {
                // A menu, list or tooltip of the app being used: it's open on purpose and goes away by itself.
                _misses = 0;
                return;
            }
            if (otherOnTop && _misses < 8)
            {
                // Another always-on-top window (or the Start menu) is over it: step in front of it quietly.
                Native.BringToTopmost(hwnd);
                return;
            }
            Refresh("covered by " + (root == IntPtr.Zero ? "nothing" : Native.ClassOf(root)));
        }

        /// <summary>Hides and shows the key again, back on screen and on top. Not more often than every half minute.</summary>
        private void Refresh(string reason, double minGapSeconds = 30)
        {
            if (!_settings.KeyVisible || _down || _refreshing || _locked || (DateTime.UtcNow - _lastRefresh).TotalSeconds < minGapSeconds)
                return;
            _lastRefresh = DateTime.UtcNow;
            _misses = 0;
            Diagnostics.Log("Showing the widget again: " + reason);
            _refreshing = true;
            try
            {
                LangMenu.IsOpen = false;
                Hide();
                KeepOnScreen();
                Show();
                Native.BringToTopmost(new WindowInteropHelper(this).Handle);
                ApplyOpacity(preview: true);
            }
            catch (Exception ex)
            {
                Diagnostics.Log("Couldn't show the widget again: " + ex.Message);
            }
            finally
            {
                _refreshing = false;
            }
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
            _card.SetLanguage(ShortCode(layout));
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
                var name = Loc.UserText(l.DisplayName, 13, (Brush)FindResource("Text2"), FontWeights.Normal);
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
                Feedback(CardTone.Info);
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
                Feedback(CardTone.Problem);
                return;
            }

            // No card after a fix (1.1.2): the key's ring says how it went. Green with a pop: fixed.
            // Blue with a shake: nothing to change or nothing selected. Red with a shake: it can't work yet.
            switch (result.Outcome)
            {
                case FixOutcome.Fixed:
                    Feedback(CardTone.Fixed);
                    App.Instance.OnFixed(result.Conversion);
                    _lastLayout = null;
                    break;
                case FixOutcome.AlreadyRight:
                case FixOutcome.NothingSelected:
                    Feedback(CardTone.Info);
                    break;
                case FixOutcome.NeedTwoKeyboards:
                    Feedback(CardTone.Problem);
                    break;
            }
        }

        /// <summary>The first-run welcome beside the key; the only time the card opens on its own.</summary>
        internal void Greet()
        {
            if (IsVisible)
                _card.Show(KeyBounds, CardTone.Info, Loc.T("GreetTitle"), Loc.T("GreetDetail"), seconds: 8);
        }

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
