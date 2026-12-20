using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using LanShifter.Pages;

namespace LanShifter
{
    /// <summary>LanShifter's main window: navigation on one side, the selected page on the other.</summary>
    public partial class MainWindow : Window
    {
        private readonly Dictionary<string, Func<FrameworkElement>> _factories;
        private readonly Dictionary<string, FrameworkElement> _pages = new Dictionary<string, FrameworkElement>();
        private string _current;

        public MainWindow()
        {
            InitializeComponent();
            var app = App.Instance;
            _factories = new Dictionary<string, Func<FrameworkElement>>
            {
                ["Dashboard"] = () => new DashboardPage(),
                ["Settings"] = () => new SettingsPage(),
                ["Dictionary"] = () => new DictionaryPage(),
                ["History"] = () => new HistoryPage(),
                ["Shortcuts"] = () => new ShortcutsPage(),
                ["Updates"] = () => new UpdatesPage(),
                ["About"] = () => new AboutPage(),
            };

            VersionLabel.Text = "v" + UpdateService.CurrentVersion;
            foreach (RadioButton item in Nav.Children)
                item.Checked += (s, e) => Show((string)((FrameworkElement)s).Tag);

            MinButton.Click += (s, e) => WindowState = WindowState.Minimized;
            MaxButton.Click += (s, e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            CloseButton.Click += (s, e) => Close();
            StateChanged += (s, e) => OnStateChanged();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) Close(); };

            app.Updates.Changed += RefreshUpdateDot;
            Closed += (s, e) => app.Updates.Changed -= RefreshUpdateDot;
            RefreshUpdateDot();
            NavDashboard.IsChecked = true;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // Windows 11: rounded corners and a dark frame for the custom title bar. Older Windows ignores these.
            var hwnd = new WindowInteropHelper(this).Handle;
            int round = 2, dark = 1;
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        }

        /// <summary>Opens a page by name: Dashboard, Settings, Dictionary, History, Shortcuts, Updates or About.</summary>
        public void Navigate(string page)
        {
            foreach (RadioButton item in Nav.Children)
                if ((string)item.Tag == page)
                {
                    if (item.IsChecked == true)
                        Show(page);
                    else
                        item.IsChecked = true;
                    return;
                }
        }

        internal string CurrentPage => _current;

        private void Show(string page)
        {
            if (!_pages.TryGetValue(page, out var view))
                _pages[page] = view = _factories[page]();
            (view as IPage)?.Refresh();
            _current = page;
            PageHost.Content = view;
            Scroller.ScrollToTop();
            if (!App.ReduceMotion)
            {
                view.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)));
                var shift = new System.Windows.Media.TranslateTransform();
                view.RenderTransform = shift;
                shift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                    new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        /// <summary>Rebuilds every page (after the interface language changes).</summary>
        internal void RefreshAll()
        {
            foreach (var p in _pages.Values)
                (p as IPage)?.Refresh();
        }

        private void RefreshUpdateDot() =>
            UpdateDot.Visibility = App.Instance.Updates.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;

        private void OnStateChanged()
        {
            // A maximised custom-chrome window overhangs the screen by its resize border; pull the content back in.
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }

    /// <summary>A page that re-reads its data whenever it's shown.</summary>
    internal interface IPage
    {
        void Refresh();
    }
}
