using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using LanShifter.Core;
using Forms = System.Windows.Forms;

namespace LanShifter
{
    public partial class App : Application
    {
        private static FontFamily _uiFont, _persianFont;

        // Built on first use: the pack:// scheme only exists once WPF's Application has initialised.
        private static Uri Base => new Uri("pack://application:,,,/");

        /// <summary>Instrument Sans for Latin, falling back to Vazirmatn for Persian and Arabic.</summary>
        public static FontFamily UiFont => _uiFont ?? (_uiFont = new FontFamily(Base, "./Fonts/#Instrument Sans, ./Fonts/#Vazirmatn, Segoe UI"));

        public static FontFamily PersianFont => _persianFont ?? (_persianFont = new FontFamily(Base, "./Fonts/#Vazirmatn, Segoe UI"));

        static App()
        {
            // Crisp rendering when the key moves between monitors with different scaling.
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
        }

        public static bool ReduceMotion => !SystemParameters.ClientAreaAnimation;

        private Mutex _single;
        private Settings _settings;
        private FixService _service;
        private PanelWindow _panel;
        private Forms.NotifyIcon _tray;

        internal KeyWindow Key { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            _single = new Mutex(true, "LanShifter.SingleInstance", out bool first);
            if (!first)
            {
                Shutdown();
                return;
            }
            base.OnStartup(e);

            _settings = Settings.Load();
            _service = new FixService(_settings);
            _service.WarmUp();

            Key = new KeyWindow(_settings, _service);
            _panel = new PanelWindow(_settings, _service);
            CreateTray();

            if (_settings.KeyVisible)
                Key.Show();

            if (_settings.FirstRun)
            {
                _settings.FirstRun = false;
                _settings.Save();
                if (_settings.KeyVisible)
                    Key.Dispatcher.BeginInvoke(new Action(() => Key.Greet()), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            _single?.Dispose();
            base.OnExit(e);
        }

        internal void TogglePanel()
        {
            if (_panel.IsVisible)
            {
                _panel.Hide();
                return;
            }
            _panel.Open(Key.IsVisible ? Key.CapBounds : (Rect?)null);
        }

        internal bool PanelOpen => _panel != null && _panel.IsVisible;

        internal void HidePanel() => _panel?.Hide();

        internal void SetKeyVisible(bool visible)
        {
            _settings.KeyVisible = visible;
            _settings.Save();
            if (visible)
            {
                Key.Show();
            }
            else
            {
                Key.Hide();
                _tray.ShowBalloonTip(3000, "LanShifter is still running",
                    "The shortcut keeps working. Click the tray icon to bring the key back.", Forms.ToolTipIcon.None);
            }
        }

        internal void OnFixed(Conversion c)
        {
            if (_tray != null)
                _tray.Text = "LanShifter: last fix " + (c.To?.DisplayName ?? "");
        }

        private void CreateTray()
        {
            _tray = new Forms.NotifyIcon { Text = "LanShifter", Visible = true };
            var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/LanShifter.ico"))?.Stream;
            if (stream != null)
                _tray.Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left && !_settings.KeyVisible)
                    SetKeyVisible(true);
                else
                    TogglePanel();
            };
        }
    }
}
