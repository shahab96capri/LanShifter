using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LanShifter.Update;

namespace LanShifter
{
    /// <summary>
    /// The small settings panel: the last fix, your keyboards, the switches, the key's look, and updates.
    /// Opens beside the key on a right-click, or from the tray icon.
    /// </summary>
    public partial class PanelWindow : Window
    {
        private bool _loading;
        private bool _shown, _closing;

        internal void Dismiss()
        {
            if (!_closing)
                Close();
        }

        public PanelWindow()
        {
            InitializeComponent();
            var app = App.Instance;

            CloseButton.Click += (s, e) => Dismiss();
            Quit.Click += (s, e) => Application.Current.Shutdown();
            HideKey.Click += (s, e) => { Dismiss(); app.SetKeyVisible(!app.Settings.KeyVisible); };
            // Like a menu: clicking anywhere else closes it.
            Deactivated += (s, e) => { if (_shown && !App.RenderingPreviews) Dispatcher.BeginInvoke(new Action(Dismiss)); };
            PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) Dismiss(); };
            Closing += (s, e) => _closing = true;

            Hook(AutoFix, on =>
            {
                app.Settings.AutoFix = on;
                app.Settings.Save();
                if (app.Auto != null)
                    app.Auto.Enabled = on;
            });
            Hook(SwitchKeyboard, on => { app.Settings.SwitchKeyboard = on; app.Settings.Save(); });
            Hook(Shortcut, on =>
            {
                app.Settings.Shortcut = on;
                app.Settings.Save();
                app.Hotkeys.Apply();
                RefreshShortcut();
            });
            Hook(StartWithWindows, on =>
            {
                try
                {
                    Settings.StartsWithWindows = on;
                }
                catch (Exception e)
                {
                    Diagnostics.Log("Couldn't change start with Windows: " + e.Message);
                    StartWithWindows.IsEnabled = false;
                }
            });
            Hook(AutoCheck, on =>
            {
                app.Settings.AutoCheckUpdates = on;
                app.Settings.Save();
                if (on)
                    app.Updates.ScheduleAutoCheck();
            });

            AutoFixDelay.ValueChanged += (s, e) =>
            {
                int ms = (int)Math.Round(AutoFixDelay.Value);
                AutoFixDelayValue.Text = ms + " ms";
                if (_loading)
                    return;
                app.Settings.PauseMs = ms;
                app.Settings.Save();
            };
            WidgetOpacity.ValueChanged += (s, e) =>
            {
                OpacityValue.Text = Math.Round(WidgetOpacity.Value) + "%";
                if (_loading)
                    return;
                app.Settings.WidgetOpacity = WidgetOpacity.Value / 100.0;
                app.Settings.Save();
                app.Key?.ApplyOpacity(preview: true);
            };
            LangEn.Checked += (s, e) => SetLanguage("en");
            LangFa.Checked += (s, e) => SetLanguage("fa");

            ActionButton.Click += async (s, e) =>
            {
                if (app.Updates.UpdateAvailable)
                    await app.Updates.InstallAsync();
                else
                    await app.Updates.CheckAsync();
            };
            OpenRelease.Click += (s, e) => OpenUrl((app.Updates.Latest?.Page ?? UpdateSource.ReleasesPage).AbsoluteUri);

            Action onUpdates = () => Dispatcher.BeginInvoke(new Action(RefreshUpdates));
            app.Updates.Changed += onUpdates;
            Closed += (s, e) => app.Updates.Changed -= onUpdates;
            Loc.Changed += Refresh;
            Closed += (s, e) => Loc.Changed -= Refresh;
        }

        private void Hook(CheckBox box, Action<bool> apply)
        {
            box.Checked += (s, e) => { if (!_loading) apply(true); };
            box.Unchecked += (s, e) => { if (!_loading) apply(false); };
        }

        private void SetLanguage(string lang)
        {
            var settings = App.Instance.Settings;
            if (_loading || settings.UiLanguage == lang)
                return;
            settings.UiLanguage = lang;
            settings.Save();
            App.Instance.ApplyLanguage();
        }

        /// <summary>Shows the panel beside the key (or in the corner of the screen when the key is hidden) and focuses it.</summary>
        internal void Open(Rect? key)
        {
            var area = key is Rect k ? WidgetPlacement.WorkAreaAt(this, k.TopLeft) : SystemParameters.WorkArea;
            Scroller.MaxHeight = Math.Max(240, area.Height - Body.Margin.Top - Body.Margin.Bottom - Body.Padding.Top - Body.Padding.Bottom - 16);
            Refresh();
            Opacity = 0;
            Show();
            UpdateLayout();
            Place(key);
            Activate();
            _shown = true;
            BeginAnimation(OpacityProperty, App.ReduceMotion ? null : new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            if (App.ReduceMotion)
                Opacity = 1;
        }

        private void Place(Rect? key)
        {
            var m = Body.Margin;
            double w = ActualWidth, h = ActualHeight;
            Rect area;
            if (key is Rect k)
            {
                area = WidgetPlacement.WorkAreaAt(this, k.TopLeft);
                // Beside the key on whichever side has room, top-aligned with it.
                Left = k.Right + 8 - m.Left;
                if (Left + w - m.Right > area.Right)
                    Left = k.Left - w - 8 + m.Right;
                Top = k.Top - m.Top;
            }
            else
            {
                area = SystemParameters.WorkArea;
                Left = area.Right - w + m.Right - 12;
                Top = area.Bottom - h + m.Bottom - 12;
            }
            Left = Math.Max(area.Left - m.Left, Math.Min(Left, area.Right - w + m.Right));
            Top = Math.Max(area.Top - m.Top, Math.Min(Top, area.Bottom - h + m.Bottom));
        }

        internal void Refresh()
        {
            var app = App.Instance;
            var settings = app.Settings;
            _loading = true;
            AutoFix.IsChecked = settings.AutoFix;
            SwitchKeyboard.IsChecked = settings.SwitchKeyboard;
            Shortcut.IsChecked = settings.Shortcut;
            AutoCheck.IsChecked = settings.AutoCheckUpdates;
            try
            {
                StartWithWindows.IsChecked = Settings.StartsWithWindows;
            }
            catch (Exception)
            {
                StartWithWindows.IsEnabled = false;
            }
            AutoFixDelay.Value = Math.Max(AutoFixDelay.Minimum, Math.Min(AutoFixDelay.Maximum, settings.PauseMs));
            AutoFixDelayValue.Text = settings.PauseMs + " ms";
            WidgetOpacity.Value = Math.Round(settings.WidgetOpacity * 100);
            OpacityValue.Text = Math.Round(WidgetOpacity.Value) + "%";
            LangEn.IsChecked = settings.UiLanguage != "fa";
            LangFa.IsChecked = settings.UiLanguage == "fa";
            _loading = false;

            VersionText.Text = "v" + UpdateService.CurrentVersion;
            HideKey.Content = Loc.T(settings.KeyVisible ? "HideWidget" : "ShowWidgetMenu");
            RefreshShortcut();
            RefreshKeyboards();
            RefreshLastFix();
            RefreshUpdates();
        }

        private void RefreshShortcut()
        {
            var settings = App.Instance.Settings;
            ShortcutKeys.Children.Clear();
            foreach (var part in settings.FixHotkey.ToString().Split('+'))
                ShortcutKeys.Children.Add(new Border
                {
                    Style = (Style)FindResource("KeyCap"),
                    Margin = new Thickness(0, 0, 4, 0),
                    Padding = new Thickness(6, 1, 6, 2),
                    Child = new TextBlock { Text = part.Trim(), FontSize = 11, FontWeight = FontWeights.SemiBold, FontFamily = App.UiFont },
                });
            bool taken = settings.Shortcut && !App.Instance.Hotkeys.Registered && !App.RenderingPreviews;
            ShortcutTaken.Text = Loc.F("ShortcutTakenPanel", settings.FixHotkey.ToString().Replace("+", " + "));
            ShortcutTaken.Visibility = taken ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshKeyboards()
        {
            var layouts = App.Instance.Fixer.Layouts;
            Keyboards.Children.Clear();
            foreach (var layout in layouts)
            {
                var label = Loc.UserText(layout.DisplayName, 12.5, (Brush)FindResource("Text"), FontWeights.SemiBold);
                label.TextTrimming = TextTrimming.None;
                var code = new TextBlock
                {
                    Text = KeyWindow.ShortCode(layout),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    FontFamily = App.UiFont,
                    Foreground = (Brush)FindResource("Cyan"),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var panel = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight };
                panel.Children.Add(code);
                panel.Children.Add(label);
                Keyboards.Children.Add(new Border { Style = (Style)FindResource("KeyCap"), Child = panel, Padding = new Thickness(8, 4, 9, 5) });
            }
            KeyboardsHint.Visibility = layouts.Select(l => l.Language).Distinct().Count() < 2 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshLastFix()
        {
            var last = App.Instance.Fixer.Last;
            bool has = last != null;
            EmptyFix.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            LastFix.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (!has)
                return;
            var before = Loc.UserText(last.Original, 12.5, (Brush)FindResource("Text2"), FontWeights.Normal);
            before.TextDecorations = TextDecorations.Strikethrough;
            var after = Loc.UserText(last.Text, 17, (Brush)FindResource("Cyan"), FontWeights.SemiBold);
            BeforeHost.Content = before;
            AfterHost.Content = after;
            Direction.Text = Loc.F("FixedDirection", last.From?.DisplayName, last.To?.DisplayName);
        }

        private void RefreshUpdates()
        {
            var u = App.Instance.Updates;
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
                    detail = Loc.F("UpdateAvailableShort", u.Latest.Version);
                    glyph = "\uE896"; actionGlyph = "\uE896"; break;
                case UpdateStage.Downloading:
                    title = Loc.T("UpdateDownloading"); progress = true; spinning = true; break;
                case UpdateStage.Verifying:
                    title = Loc.T("UpdateVerifying"); detail = Loc.T("UpdateVerifyingDetail"); glyph = "\uE72E"; progress = true; break;
                case UpdateStage.Installing:
                    title = Loc.T("UpdateInstalling"); detail = Loc.T("UpdateInstallingDetail"); spinning = true; break;
                case UpdateStage.Completed:
                    title = Loc.T("UpdateCompleted"); detail = Loc.F("UpdateCompletedDetail", u.Completed ?? UpdateService.CurrentVersion.ToString());
                    glyph = "\uE73E"; tone = "Success"; break;
                case UpdateStage.Failed:
                    title = Loc.T("UpdateFailed"); detail = u.Error ?? ""; glyph = "\uE783"; tone = "Error";
                    if (u.UpdateAvailable) action = "TryAgain";
                    break;
                default:
                    title = Loc.T("UpdateIdleShort"); break;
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

            // Installed · latest · last checked
            string latest = u.Latest != null ? "v" + u.Latest.Version : Loc.T("NotCheckedYet");
            string checkedAt = u.LastCheck is DateTime t ? Loc.DateTime(t) : Loc.T("Never");
            Versions.Text = Loc.F("VersionsLine", "v" + UpdateService.CurrentVersion, latest) + "\n" + Loc.F("CheckedLine", checkedAt);

            ProgressArea.Visibility = progress ? Visibility.Visible : Visibility.Collapsed;
            Bar.Value = u.Progress;
            Percent.Text = Math.Round(u.Progress * 100).ToString(CultureInfo.InvariantCulture) + "%";
            Bytes.Text = u.Total > 0 ? $"{u.Received / 1048576.0:0.0} / {u.Total / 1048576.0:0.0} MB" : "";

            ActionLabel.Text = Loc.T(u.UpdateAvailable && u.Stage != UpdateStage.Failed ? "UpdateNow" : action);
            ActionIcon.Text = actionGlyph;
            ActionButton.IsEnabled = !u.Busy;

            // What's new, while a newer version is waiting.
            var release = u.Latest;
            bool showNotes = release != null && u.UpdateAvailable;
            NotesBox.Visibility = showNotes ? Visibility.Visible : Visibility.Collapsed;
            if (showNotes)
            {
                NotesTitle.Text = Loc.F("ReleaseNotesFor", release.Version);
                string notes = PlainNotes(release.Notes);
                Notes.Text = notes.Length == 0 ? Loc.T("ReleaseNotesNone") : notes;
                Notes.FlowDirection = notes.Length == 0 ? Loc.Flow : Loc.FlowOf(notes);
                Notes.FontFamily = Loc.FontOf(Notes.Text);
            }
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
