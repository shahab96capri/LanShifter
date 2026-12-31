using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using LanShifter.Core;
using Forms = System.Windows.Forms;

namespace LanShifter
{
    public partial class App : Application
    {
        private static FontFamily _uiFont, _persianFont, _persianUiFont;

        // Built on first use: the pack:// scheme only exists once WPF's Application has initialised.
        private static Uri Base => new Uri("pack://application:,,,/");

        /// <summary>Instrument Sans for Latin, falling back to Vazirmatn for Persian and Arabic.</summary>
        public static FontFamily UiFont => _uiFont ?? (_uiFont = new FontFamily(Base, "./Fonts/#Instrument Sans, ./Fonts/#Vazirmatn, Segoe UI"));

        /// <summary>Vazirmatn, for the person's Persian and Arabic text.</summary>
        public static FontFamily PersianFont => _persianFont ?? (_persianFont = new FontFamily(Base, "./Fonts/#Vazirmatn, Segoe UI"));

        /// <summary>The interface font in Persian: Vazirmatn first (it has Latin letters too), then Instrument Sans.</summary>
        public static FontFamily PersianUiFont => _persianUiFont ?? (_persianUiFont = new FontFamily(Base, "./Fonts/#Vazirmatn, ./Fonts/#Instrument Sans, Segoe UI"));

        static App()
        {
            // Crisp rendering when windows move between monitors with different scaling.
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
        }

        /// <summary>True when Windows' "Show animations" is off, and while rendering previews.</summary>
        public static bool ReduceMotion => RenderingPreviews || !SystemParameters.ClientAreaAnimation;

        internal static bool RenderingPreviews { get; set; }

        internal static App Instance => (App)Current;

        private Mutex _single;
        private Forms.NotifyIcon _tray;
        private PanelWindow _panel;

        internal Settings Settings { get; private set; }
        internal FixService Fixer { get; private set; }
        internal UpdateService Updates { get; private set; }
        internal HotkeyService Hotkeys { get; private set; }
        internal KeyWindow Key { get; private set; }
        internal AutoFixService Auto { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += OnUnhandled;
            bool render = e.Args.Length >= 2 && e.Args[0] == "--render-ui";

            if (!render)
            {
                _single = new Mutex(true, "LanShifter.SingleInstance", out bool first);
                if (!first)
                {
                    Shutdown();
                    return;
                }
            }
            base.OnStartup(e);

            Settings = render ? new Settings { FirstRun = false, Persist = false } : Settings.Load();
            Loc.Apply(Settings.UiLanguage);
            Fixer = new FixService(Settings);
            Fixer.WarmUp();
            Updates = new UpdateService(Settings);
            Hotkeys = new HotkeyService(Settings);
            Hotkeys.Pressed += () => Key?.Fix();

            if (render)
            {
                UiRenderer.Run(e.Args[1]);
                return;
            }

            Updates.OnStartup();
            Hotkeys.Apply();
            Key = new KeyWindow(Settings, Fixer);
            Auto = new AutoFixService(Settings);
            Auto.Start();
            CreateTray();

            if (Settings.KeyVisible)
                Key.Show();

            if (Settings.FirstRun)
            {
                Settings.FirstRun = false;
                Settings.Save();
                if (Settings.KeyVisible)
                    Key.Dispatcher.BeginInvoke(new Action(() => Key.Greet()), DispatcherPriority.ApplicationIdle);
            }

            if (Updates.Stage == Update.UpdateStage.Completed)
                ShowTrayNote(Loc.T("UpdateCompleted"), Loc.F("UpdateCompletedDetail", Updates.Completed));
            else if (Updates.Stage == Update.UpdateStage.Failed)
                ShowPanel();

            Updates.ScheduleAutoCheck();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            Hotkeys?.Dispose();
            Auto?.Dispose();
            _single?.Dispose();
            base.OnExit(e);
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // Log and keep running: a tray utility that vanishes is worse than one that skips a step.
            Diagnostics.Log("Unexpected error: " + e.Exception);
            e.Handled = true;
        }

        // ------------------------------------------------------------ settings panel

        /// <summary>Opens the small settings panel beside the key (or in the screen corner when the key is hidden).</summary>
        internal void ShowPanel()
        {
            _panel?.Dismiss();
            _panel = new PanelWindow();
            _panel.Closed += (s, e) => { if (ReferenceEquals(s, _panel)) _panel = null; };
            _panel.Open(Key != null && Key.IsVisible ? Key.KeyBounds : (Rect?)null);
        }

        internal void ApplyLanguage()
        {
            Loc.Apply(Settings.UiLanguage);
            BuildTrayMenu();
        }

        // ------------------------------------------------------------ widget

        internal void SetKeyVisible(bool visible)
        {
            Settings.KeyVisible = visible;
            Settings.Save();
            if (visible)
            {
                Key.Show();
            }
            else
            {
                Key.Hide();
                ShowTrayNote(Loc.T("StillRunning"), Loc.T("StillRunningDetail"));
            }
            BuildTrayMenu();
        }

        internal void OnFixed(Conversion c)
        {
            if (_tray != null)
                _tray.Text = Clip("LanShifter: " + (c.To?.DisplayName ?? ""), 63);
        }

        internal void NotifyUpdateAvailable(string version)
        {
            ShowTrayNote(Loc.T("UpdateAvailable"), Loc.F("UpdateAvailableDetail", version));
        }

        internal void ShowTrayNote(string title, string text)
        {
            if (_tray == null)
                return;
            _tray.ShowBalloonTip(4000, title, string.IsNullOrEmpty(text) ? " " : text, Forms.ToolTipIcon.None);
        }

        // ------------------------------------------------------------ tray

        private void CreateTray()
        {
            _tray = new Forms.NotifyIcon { Text = "LanShifter", Visible = true };
            var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/LanShifter.ico"))?.Stream;
            if (stream != null)
                _tray.Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left)
                    ShowPanel();
            };
            _tray.BalloonTipClicked += (s, e) => ShowPanel();
            BuildTrayMenu();
        }

        private void BuildTrayMenu()
        {
            if (_tray == null)
                return;
            var menu = new Forms.ContextMenuStrip { RightToLeft = Loc.IsRtl ? Forms.RightToLeft.Yes : Forms.RightToLeft.No };
            menu.Items.Add(Loc.T("Settings"), null, (s, e) => ShowPanel());
            var autoItem = new Forms.ToolStripMenuItem(Loc.T("AutoFix")) { Checked = Settings.AutoFix };
            autoItem.Click += (s, e) =>
            {
                Settings.AutoFix = !Settings.AutoFix;
                Settings.Save();
                if (Auto != null)
                    Auto.Enabled = Settings.AutoFix;
                BuildTrayMenu();
            };
            menu.Items.Add(autoItem);
            menu.Items.Add(Loc.T(Settings.KeyVisible ? "HideWidget" : "ShowWidgetMenu"), null, (s, e) => SetKeyVisible(!Settings.KeyVisible));
            menu.Items.Add(Loc.T("CheckForUpdates"), null, async (s, e) => { ShowPanel(); await Updates.CheckAsync(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(Loc.T("Quit"), null, (s, e) => Shutdown());
            var old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = menu;
            old?.Dispose();
        }

        private static string Clip(string s, int max) => s.Length <= max ? s : s.Substring(0, max);
    }
}
