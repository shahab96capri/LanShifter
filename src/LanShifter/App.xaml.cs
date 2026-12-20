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
        private MainWindow _main;
        private bool _exiting;

        internal Settings Settings { get; private set; }
        internal FixService Fixer { get; private set; }
        internal History History { get; private set; }
        internal PersonalDictionary Dictionary { get; private set; }
        internal UpdateService Updates { get; private set; }
        internal HotkeyService Hotkeys { get; private set; }
        internal KeyWindow Key { get; private set; }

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
            History = new History(render ? UiRenderer.SampleFolder() : Settings.Folder);
            Dictionary = new PersonalDictionary(render ? UiRenderer.SampleFolder() : Settings.Folder);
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
                ShowMain("Updates");

            Updates.ScheduleAutoCheck();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _exiting = true;
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            Hotkeys?.Dispose();
            _single?.Dispose();
            base.OnExit(e);
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // Log and keep running: a tray utility that vanishes is worse than one that skips a step.
            Diagnostics.Log("Unexpected error: " + e.Exception);
            e.Handled = true;
        }

        // ------------------------------------------------------------ main window

        internal MainWindow MainView => _main;

        internal void ShowMain(string page = null)
        {
            if (_main == null)
            {
                _main = new MainWindow();
                _main.Closing += (s, e) =>
                {
                    // Closing only hides it; LanShifter keeps running in the tray.
                    if (_exiting)
                        return;
                    e.Cancel = true;
                    _main.Hide();
                };
            }
            if (page != null)
                _main.Navigate(page);
            else if (_main.IsVisible)
                _main.Navigate(_main.CurrentPage ?? "Dashboard");
            if (_main.WindowState == WindowState.Minimized)
                _main.WindowState = WindowState.Normal;
            _main.Show();
            _main.Activate();
        }

        internal void ApplyLanguage()
        {
            Loc.Apply(Settings.UiLanguage);
            BuildTrayMenu();
            _main?.RefreshAll();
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
            if (Settings.KeepHistory)
                History.Add(new HistoryEntry { Time = DateTime.UtcNow, Original = c.Original, Fixed = c.Text, From = c.From?.DisplayName, To = c.To?.DisplayName });
        }

        internal void NotifyUpdateAvailable(string version)
        {
            ShowTrayNote(Loc.T("UpdateAvailable"), Loc.F("UpdateAvailableDetail", version));
            _trayClickOpensUpdates = true;
        }

        private bool _trayClickOpensUpdates;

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
                    ShowMain();
            };
            _tray.BalloonTipClicked += (s, e) =>
            {
                ShowMain(_trayClickOpensUpdates ? "Updates" : null);
                _trayClickOpensUpdates = false;
            };
            BuildTrayMenu();
        }

        private void BuildTrayMenu()
        {
            if (_tray == null)
                return;
            var menu = new Forms.ContextMenuStrip { RightToLeft = Loc.IsRtl ? Forms.RightToLeft.Yes : Forms.RightToLeft.No };
            menu.Items.Add(Loc.T("OpenLanShifter"), null, (s, e) => ShowMain());
            menu.Items.Add(Loc.T(Settings.KeyVisible ? "HideWidget" : "ShowWidgetMenu"), null, (s, e) => SetKeyVisible(!Settings.KeyVisible));
            menu.Items.Add(Loc.T("CheckForUpdates"), null, async (s, e) => { ShowMain("Updates"); await Updates.CheckAsync(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(Loc.T("Quit"), null, (s, e) => Shutdown());
            var old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = menu;
            old?.Dispose();
        }

        private static string Clip(string s, int max) => s.Length <= max ? s : s.Substring(0, max);
    }
}
