using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LanShifter.Pages
{
    public partial class DashboardPage : UserControl, IPage
    {
        private bool _loading;

        public DashboardPage()
        {
            InitializeComponent();
            var app = App.Instance;
            SeeAll.Click += (s, e) => Owner?.Navigate("History");
            OpenDictionary.Click += (s, e) => Owner?.Navigate("Dictionary");
            OpenShortcuts.Click += (s, e) => Owner?.Navigate("Shortcuts");
            UpdateBannerButton.Click += (s, e) => Owner?.Navigate("Updates");
            ShortcutToggle.Checked += (s, e) => SetShortcut(true);
            ShortcutToggle.Unchecked += (s, e) => SetShortcut(false);

            app.History.Changed += Refresh;
            app.Updates.Changed += Refresh;
        }

        private MainWindow Owner => Window.GetWindow(this) as MainWindow;

        private void SetShortcut(bool on)
        {
            if (_loading)
                return;
            App.Instance.Settings.Shortcut = on;
            App.Instance.Settings.Save();
            App.Instance.Hotkeys.Apply();
            Refresh();
        }

        public void Refresh()
        {
            var app = App.Instance;
            _loading = true;
            ShortcutToggle.IsChecked = app.Settings.Shortcut;
            _loading = false;

            Welcome.Text = Loc.T("Welcome");
            string arrow = Loc.IsRtl ? "\uE72B" : "\uE72A";
            SeeAllArrow.Text = arrow;
            DictArrow.Text = ShortArrow.Text = Loc.IsRtl ? "\uE76B" : "\uE76C";

            // Readiness: are there two keyboards to switch between, and does the shortcut work?
            int languages = app.Fixer.Layouts.Select(l => l.Language).Distinct().Count();
            string shortcut = app.Settings.FixHotkey.ToString().Replace("+", " + ");
            if (languages < 2)
                SetStatus(false, Loc.T("StatusNeedKeyboards"), Loc.T("StatusNeedKeyboardsDetail"));
            else if (app.Settings.Shortcut && !app.Hotkeys.Registered)
                SetStatus(false, Loc.T("StatusShortcutTaken"), Loc.F("StatusShortcutTakenDetail", shortcut));
            else if (app.Settings.Shortcut)
                SetStatus(true, Loc.T("StatusReady"), Loc.F("StatusReadyDetail", shortcut));
            else
                SetStatus(true, Loc.T("StatusReady"), Loc.T("StatusReadyNoShortcut"));

            // Recent corrections
            Recent.Children.Clear();
            foreach (var entry in app.History.Entries.Take(3))
                Recent.Children.Add(Rows.History(entry, compact: true));
            RecentEmpty.Visibility = app.History.Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RecentEmpty.Text = app.Settings.KeepHistory ? Loc.T("NoHistoryYet") : Loc.T("HistoryOff");

            DictionaryCount.Text = app.Dictionary.Words.Count == 0 ? Loc.T("DictionaryCardEmpty") : Loc.F("DictionaryCardCount", app.Dictionary.Words.Count);
            ShortcutSummary.Text = app.Settings.Shortcut ? shortcut : Loc.T("ShortcutOff");
            ShortcutSummary.FlowDirection = app.Settings.Shortcut ? FlowDirection.LeftToRight : Loc.Flow;

            var updates = app.Updates;
            UpdateBanner.Visibility = updates.UpdateAvailable && !updates.Busy ? Visibility.Visible : Visibility.Collapsed;
            if (updates.UpdateAvailable)
                UpdateBannerText.Text = Loc.F("UpdateBanner", updates.Latest.Version);
        }

        private void SetStatus(bool ok, string title, string detail)
        {
            var brush = (System.Windows.Media.Brush)FindResource(ok ? "Success" : "Warning");
            StatusDisc.Fill = brush;
            StatusTitle.Foreground = brush;
            StatusGlyph.Text = ok ? "\uE73E" : "\uE7BA";
            StatusTitle.Text = title;
            StatusText.Text = detail;
        }
    }
}
