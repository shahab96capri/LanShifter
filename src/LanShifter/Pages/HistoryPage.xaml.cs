using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LanShifter.Pages
{
    public partial class HistoryPage : UserControl, IPage
    {
        private const int PageSize = 60;
        private int _shown = PageSize;
        private bool _confirmClear;
        private readonly DispatcherTimer _confirmTimer = new DispatcherTimer { Interval = System.TimeSpan.FromSeconds(4) };

        public HistoryPage()
        {
            InitializeComponent();
            _confirmTimer.Tick += (s, e) => ResetClear();
            ClearButton.Click += (s, e) =>
            {
                // Two clicks: the first asks "Click again to clear", so one stray click can't erase everything.
                if (!_confirmClear)
                {
                    _confirmClear = true;
                    ClearLabel.Text = Loc.T("ClearHistoryConfirm");
                    _confirmTimer.Start();
                    return;
                }
                ResetClear();
                App.Instance.History.Clear();
                Refresh();
            };
            More.Click += (s, e) => { _shown += PageSize; Refresh(); };
            TurnOn.Click += (s, e) =>
            {
                App.Instance.Settings.KeepHistory = true;
                App.Instance.Settings.Save();
                Refresh();
            };
            App.Instance.History.Changed += () => { if (IsVisible) Refresh(); };
        }

        private void ResetClear()
        {
            _confirmTimer.Stop();
            _confirmClear = false;
            ClearLabel.SetResourceReference(TextBlock.TextProperty, "s.ClearHistory");
        }

        public void Refresh()
        {
            var history = App.Instance.History;
            var entries = history.Entries;
            List.Children.Clear();
            foreach (var entry in entries.Take(_shown))
            {
                var e = entry;
                List.Children.Add(Rows.History(e, compact: false, onDelete: () => { history.Remove(e); Refresh(); }));
            }
            Empty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            More.Visibility = entries.Count > _shown ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.IsEnabled = entries.Count > 0;
            OffNotice.Visibility = App.Instance.Settings.KeepHistory ? Visibility.Collapsed : Visibility.Visible;
            Summary.Text = entries.Count == 0 ? Loc.T("HistoryIntro") : Loc.F("HistorySummary", entries.Count, history.CountToday);
        }
    }
}
