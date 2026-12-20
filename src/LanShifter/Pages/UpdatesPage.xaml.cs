using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LanShifter.Update;

namespace LanShifter.Pages
{
    public partial class UpdatesPage : UserControl, IPage
    {
        private bool _loading;

        public UpdatesPage()
        {
            InitializeComponent();
            var updates = App.Instance.Updates;
            ActionButton.Click += async (s, e) =>
            {
                if (updates.UpdateAvailable)
                    await updates.InstallAsync();
                else
                    await updates.CheckAsync();
            };
            OpenRelease.Click += (s, e) => OpenUrl((updates.Latest?.Page ?? UpdateSource.ReleasesPage).AbsoluteUri);
            AutoCheck.Checked += (s, e) => SetAuto(true);
            AutoCheck.Unchecked += (s, e) => SetAuto(false);
            updates.Changed += () => { if (IsLoaded) Refresh(); };
        }

        private void SetAuto(bool on)
        {
            if (_loading)
                return;
            App.Instance.Settings.AutoCheckUpdates = on;
            App.Instance.Settings.Save();
            if (on)
                App.Instance.Updates.ScheduleAutoCheck();
        }

        internal static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                Diagnostics.Log("Couldn't open " + url + ": " + e.Message);
            }
        }

        public void Refresh()
        {
            var u = App.Instance.Updates;
            _loading = true;
            AutoCheck.IsChecked = App.Instance.Settings.AutoCheckUpdates;
            _loading = false;

            Installed.Text = "v" + UpdateService.CurrentVersion;
            if (u.Latest != null)
            {
                LatestText.Text = "v" + u.Latest.Version;
                LatestText.FlowDirection = FlowDirection.LeftToRight;
                LatestText.HorizontalAlignment = HorizontalAlignment.Left;
            }
            else
            {
                LatestText.Text = Loc.T("NotCheckedYet");
                LatestText.FlowDirection = Loc.Flow;
                LatestText.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            LastChecked.Text = u.LastCheck is DateTime t ? Loc.DateTime(t) : Loc.T("Never");

            string title, detail = "", glyph = "\uE895", tone = "Cyan", action = "CheckForUpdates", actionGlyph = "\uE72C";
            bool spinning = false, progress = false;
            switch (u.Stage)
            {
                case UpdateStage.Checking:
                    title = Loc.T("UpdateChecking"); spinning = true; break;
                case UpdateStage.UpToDate:
                    title = Loc.T("UpdateUpToDate"); glyph = "\uE73E"; tone = "Success"; break;
                case UpdateStage.Available:
                    title = Loc.T("UpdateAvailable");
                    detail = Loc.F("UpdateAvailableDetail", u.Latest.Version);
                    glyph = "\uE896"; action = "UpdateNow"; actionGlyph = "\uE896"; break;
                case UpdateStage.Downloading:
                    title = Loc.T("UpdateDownloading"); progress = true; spinning = true; break;
                case UpdateStage.Verifying:
                    title = Loc.T("UpdateVerifying"); detail = Loc.T("UpdateVerifyingDetail"); glyph = "\uE72E"; spinning = false; progress = true; break;
                case UpdateStage.Installing:
                    title = Loc.T("UpdateInstalling"); detail = Loc.T("UpdateInstallingDetail"); spinning = true; break;
                case UpdateStage.Completed:
                    title = Loc.T("UpdateCompleted"); detail = Loc.F("UpdateCompletedDetail", u.Completed ?? UpdateService.CurrentVersion.ToString());
                    glyph = "\uE73E"; tone = "Success"; break;
                case UpdateStage.Failed:
                    title = Loc.T("UpdateFailed"); detail = u.Error ?? ""; glyph = "\uE783"; tone = "Error";
                    if (u.UpdateAvailable) { action = "TryAgain"; actionGlyph = "\uE72C"; }
                    break;
                default:
                    title = Loc.T("UpdateIdle"); detail = Loc.T("UpdateIdleDetail"); break;
            }

            StatusTitle.Text = title;
            StatusDetail.Text = detail;
            StatusDetail.Visibility = detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var brush = (Brush)FindResource(tone);
            StatusGlyph.Text = glyph;
            StatusGlyph.Foreground = brush;
            StatusTitle.Foreground = tone == "Cyan" ? (Brush)FindResource("Text") : brush;
            StatusDisc.Fill = new SolidColorBrush(((SolidColorBrush)brush).Color) { Opacity = 0.16 };

            if (spinning && !App.ReduceMotion)
                Spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever });
            else
                Spin.BeginAnimation(RotateTransform.AngleProperty, null);

            ProgressArea.Visibility = progress ? Visibility.Visible : Visibility.Collapsed;
            Bar.Value = u.Progress;
            Percent.Text = Math.Round(u.Progress * 100).ToString(CultureInfo.InvariantCulture) + "%";
            Bytes.Text = u.Total > 0 ? $"{u.Received / 1048576.0:0.0} / {u.Total / 1048576.0:0.0} MB" : "";

            ActionLabel.Text = Loc.T(u.UpdateAvailable && u.Stage != UpdateStage.Failed ? "UpdateNow" : action);
            ActionIcon.Text = actionGlyph;
            ActionButton.IsEnabled = !u.Busy;

            // Release notes, with Markdown markers stripped to plain text.
            var release = u.Latest;
            NotesTitle.Text = release == null ? Loc.T("ReleaseNotes") : Loc.F("ReleaseNotesFor", release.Version);
            string notes = release == null ? Loc.T("ReleaseNotesEmpty") : PlainNotes(release.Notes);
            Notes.Text = notes.Length == 0 ? Loc.T("ReleaseNotesNone") : notes;
            Notes.FlowDirection = release == null ? Loc.Flow : Loc.FlowOf(notes);
            Notes.FontFamily = Loc.FontOf(Notes.Text);
        }

        /// <summary>Release notes as readable text: headings, bullets, bold and links simplified.</summary>
        internal static string PlainNotes(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
                return "";
            string s = markdown.Replace("\r\n", "\n");
            s = Regex.Replace(s, @"^#{1,6}\s*", "", RegexOptions.Multiline);
            s = Regex.Replace(s, @"^\s*[-*+]\s+", "•  ", RegexOptions.Multiline);
            s = Regex.Replace(s, @"\*\*(.+?)\*\*", "$1");
            s = Regex.Replace(s, @"`([^`]+)`", "$1");
            s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            s = s.Trim();
            return s.Length > 4000 ? s.Substring(0, 4000) + "…" : s;
        }
    }
}
