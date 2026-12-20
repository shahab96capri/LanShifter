using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LanShifter.Pages
{
    public partial class SettingsPage : UserControl, IPage
    {
        private bool _loading;

        public SettingsPage()
        {
            InitializeComponent();
            Hook(SwitchKeyboard, on => { Settings.SwitchKeyboard = on; Settings.Save(); });
            Hook(KeepHistory, on => { Settings.KeepHistory = on; Settings.Save(); });
            Hook(AutoUpdates, on =>
            {
                Settings.AutoCheckUpdates = on;
                Settings.Save();
                if (on)
                    App.Instance.Updates.ScheduleAutoCheck();
            });
            Hook(ShowWidget, on => App.Instance.SetKeyVisible(on));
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

            LangEn.Checked += (s, e) => SetLanguage("en");
            LangFa.Checked += (s, e) => SetLanguage("fa");
            WidgetOpacity.ValueChanged += (s, e) =>
            {
                OpacityValue.Text = Math.Round(WidgetOpacity.Value) + "%";
                if (_loading)
                    return;
                Settings.WidgetOpacity = WidgetOpacity.Value / 100.0;
                Settings.Save();
                App.Instance.Key?.ApplyOpacity(preview: true);
            };
            ResetPosition.Click += (s, e) => App.Instance.Key?.ResetPosition();
        }

        private static Settings Settings => App.Instance.Settings;

        private void Hook(CheckBox box, Action<bool> apply)
        {
            box.Checked += (s, e) => { if (!_loading) apply(true); };
            box.Unchecked += (s, e) => { if (!_loading) apply(false); };
        }

        private void SetLanguage(string lang)
        {
            if (_loading || Settings.UiLanguage == lang)
                return;
            Settings.UiLanguage = lang;
            Settings.Save();
            App.Instance.ApplyLanguage();
        }

        public void Refresh()
        {
            _loading = true;
            SwitchKeyboard.IsChecked = Settings.SwitchKeyboard;
            KeepHistory.IsChecked = Settings.KeepHistory;
            AutoUpdates.IsChecked = Settings.AutoCheckUpdates;
            ShowWidget.IsChecked = Settings.KeyVisible;
            try
            {
                StartWithWindows.IsChecked = Settings.StartsWithWindows;
            }
            catch (Exception)
            {
                StartWithWindows.IsEnabled = false;
            }
            LangEn.IsChecked = Settings.UiLanguage == "en";
            LangFa.IsChecked = Settings.UiLanguage == "fa";
            WidgetOpacity.Value = Math.Round(Settings.WidgetOpacity * 100);
            OpacityValue.Text = Math.Round(WidgetOpacity.Value) + "%";
            _loading = false;

            var layouts = App.Instance.Fixer.Layouts;
            Keyboards.Children.Clear();
            foreach (var layout in layouts)
            {
                var label = Rows.UserText(layout.DisplayName, 12.5, (System.Windows.Media.Brush)FindResource("Text"), FontWeights.SemiBold);
                label.TextTrimming = TextTrimming.None;
                var code = new TextBlock
                {
                    Text = (layout.Language ?? "").ToUpperInvariant(),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = (System.Windows.Media.Brush)FindResource("Cyan"),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var panel = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight };
                panel.Children.Add(code);
                panel.Children.Add(label);
                Keyboards.Children.Add(new Border { Style = (Style)FindResource("KeyCap"), Child = panel, Padding = new Thickness(10, 5, 10, 6) });
            }
            KeyboardsHint.Visibility = layouts.Select(l => l.Language).Distinct().Count() < 2 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
