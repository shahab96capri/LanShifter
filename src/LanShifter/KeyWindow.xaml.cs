using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LanShifter.Core;

namespace LanShifter
{
    /// <summary>The floating key. Click to fix, drag to move, right-click for settings.</summary>
    public partial class KeyWindow : Window
    {
        private const int HotkeyId = 0x4C53;
        private readonly Settings _settings;
        private readonly FixService _service;
        private readonly SlipWindow _slip = new SlipWindow();
        private HwndSource _source;

        private bool _down, _dragging;
        private Native.POINT _downCursor;
        private double _downLeft, _downTop;

        internal KeyWindow(Settings settings, FixService service)
        {
            _settings = settings;
            _service = service;
            InitializeComponent();

            Cap.MouseEnter += (s, e) => Cap.Hover(true);
            Cap.MouseLeave += (s, e) => Cap.Hover(false);
            Cap.MouseLeftButtonDown += OnDown;
            Cap.MouseMove += OnMove;
            Cap.MouseLeftButtonUp += OnUp;
            Cap.MouseRightButtonUp += (s, e) => { e.Handled = true; ((App)Application.Current).TogglePanel(); };
            Cap.LostMouseCapture += (s, e) => { if (_down) { _down = false; Cap.Press(false); } };

            Loaded += (s, e) => { PlaceInitially(); RefreshLegends(); };
        }

        internal bool HotkeyRegistered { get; private set; }

        /// <summary>The key's rectangle on screen in device-independent units, for placing the slip and panel.</summary>
        internal Rect CapBounds => new Rect(Left + Cap.Margin.Left, Top + Cap.Margin.Top, Cap.ActualWidth, Cap.ActualHeight);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeNoActivate(hwnd);
            _source = HwndSource.FromHwnd(hwnd);
            _source.AddHook(WndProc);
            ApplyShortcut();
        }

        protected override void OnClosed(EventArgs e)
        {
            if (HotkeyRegistered)
                Native.UnregisterHotKey(_source.Handle, HotkeyId);
            _slip.Close();
            base.OnClosed(e);
        }

        internal void ApplyShortcut()
        {
            if (_source == null)
                return;
            if (HotkeyRegistered)
                Native.UnregisterHotKey(_source.Handle, HotkeyId);
            HotkeyRegistered = _settings.Shortcut &&
                Native.RegisterHotKey(_source.Handle, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, Native.VK_SPACE);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(Native.MA_NOACTIVATE);
            }
            if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                Fix();
            }
            return IntPtr.Zero;
        }

        /// <summary>Shows the two scripts you switch between: S on one side, س on the other.</summary>
        internal void RefreshLegends()
        {
            var layouts = _service.Layouts;
            var latin = layouts.FirstOrDefault(l => IsLatin(l.Legend(ScanCodes.KeyS)));
            var other = layouts.FirstOrDefault(l => l != latin && l.Language != latin?.Language);
            string first = latin?.Legend(ScanCodes.KeyS) ?? "S";
            string second = other?.Legend(ScanCodes.KeyS) ?? "س";
            Cap.SetLegends(first, second);
        }

        private static bool IsLatin(string s) => s.Length > 0 && s[0] < 0x250 && char.IsLetter(s[0]);

        // ------------------------------------------------------------ mouse

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _down = true;
            _dragging = false;
            Native.GetCursorPos(out _downCursor);
            _downLeft = Left;
            _downTop = Top;
            Cap.CaptureMouse();
            Cap.Press(true);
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
                Cap.Press(false);
                _slip.HideNow();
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
            Cap.ReleaseMouseCapture();
            Cap.Press(false);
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
            // The settings panel has focus: close it instead of copying from it.
            var app = (App)Application.Current;
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
            if (app.PanelOpen || pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id)
            {
                app.HidePanel();
                return;
            }

            RefreshLegends();
            var result = await _service.FixAsync();
            var c = result.Conversion;
            switch (result.Outcome)
            {
                case FixOutcome.Fixed:
                    Cap.Celebrate(secondLegend: !IsLatin(c.To?.Legend(ScanCodes.KeyS) ?? ""));
                    _slip.Show(CapBounds, Preview(c.Text), $"{c.From?.DisplayName} to {c.To?.DisplayName}", SlipTone.Fixed);
                    ((App)Application.Current).OnFixed(c);
                    break;
                case FixOutcome.AlreadyRight:
                    Cap.Shake();
                    _slip.Show(CapBounds, "Looks right already", "Nothing was changed", SlipTone.Quiet);
                    break;
                case FixOutcome.NothingSelected:
                    Cap.Shake();
                    _slip.Show(CapBounds, "Select some text first", "Then press the key again", SlipTone.Quiet);
                    break;
                case FixOutcome.NeedTwoKeyboards:
                    Cap.Shake();
                    _slip.Show(CapBounds, "Add a second keyboard language", "Windows Settings, Time & language", SlipTone.Problem);
                    break;
            }
        }

        internal void Greet() =>
            _slip.Show(CapBounds, "Select mistyped text, then press this key", "Right-click it for settings", SlipTone.Quiet, seconds: 6);

        private static string Preview(string text)
        {
            string line = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return line.Length > 40 ? line.Substring(0, 39).TrimEnd() + "…" : line;
        }

        // ------------------------------------------------------------ placement

        private void PlaceInitially()
        {
            var area = SystemParameters.WorkArea;
            if (_settings.Left.HasValue && _settings.Top.HasValue)
            {
                Left = _settings.Left.Value;
                Top = _settings.Top.Value;
            }
            else
            {
                Left = area.Right - Width - 24;
                Top = area.Bottom - Height - 96;
            }
            KeepOnScreen();
        }

        private void KeepOnScreen()
        {
            var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                             SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            Left = Math.Max(v.Left - Cap.Margin.Left, Math.Min(Left, v.Right - Width + Cap.Margin.Right));
            Top = Math.Max(v.Top - Cap.Margin.Top, Math.Min(Top, v.Bottom - Height + Cap.Margin.Bottom));
        }
    }
}
