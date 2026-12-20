using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LanShifter.Pages
{
    public partial class ShortcutsPage : UserControl, IPage
    {
        private bool _loading, _recording;

        public ShortcutsPage()
        {
            InitializeComponent();
            Enabled.Checked += (s, e) => SetEnabled(true);
            Enabled.Unchecked += (s, e) => SetEnabled(false);
            ChangeButton.Click += (s, e) => { if (_recording) StopRecording(); else StartRecording(); };
            ResetButton.Click += (s, e) => Use(Hotkey.Default);
            Recorder.PreviewKeyDown += OnRecorderKey;
            Recorder.LostKeyboardFocus += (s, e) => { if (_recording && !ChangeButton.IsKeyboardFocused) StopRecording(); };
        }

        private static Settings Settings => App.Instance.Settings;

        private void SetEnabled(bool on)
        {
            if (_loading)
                return;
            Settings.Shortcut = on;
            Settings.Save();
            App.Instance.Hotkeys.Apply();
            Refresh();
        }

        private void StartRecording()
        {
            _recording = true;
            // Free the current shortcut while recording, so pressing it is captured here.
            App.Instance.Hotkeys.Suspend();
            Keys.Visibility = Visibility.Collapsed;
            RecordingHint.Visibility = Visibility.Visible;
            ChangeButton.SetResourceReference(ContentProperty, "s.Cancel");
            Recorder.BorderBrush = (Brush)FindResource("Blue");
            Message.Visibility = Visibility.Collapsed;
            Recorder.Focus();
            Keyboard.Focus(Recorder);
        }

        private void StopRecording()
        {
            _recording = false;
            Keys.Visibility = Visibility.Visible;
            RecordingHint.Visibility = Visibility.Collapsed;
            ChangeButton.SetResourceReference(ContentProperty, "s.Change");
            Recorder.BorderBrush = (Brush)FindResource("Hairline");
            App.Instance.Hotkeys.Apply();
        }

        private void OnRecorderKey(object sender, KeyEventArgs e)
        {
            if (!_recording)
                return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                StopRecording();
                return;
            }
            if (Hotkey.IsModifier(key))
                return; // wait for the main key
            var mods = Keyboard.Modifiers;
            if (Native.IsDown(Native.VK_LWIN) || Native.IsDown(Native.VK_RWIN))
                mods |= ModifierKeys.Windows;
            var hotkey = new Hotkey(mods, key);
            if (!hotkey.IsValid)
            {
                ShowMessage(Loc.T("ShortcutNeedsModifier"), ok: false);
                return;
            }
            StopRecording();
            Use(hotkey);
        }

        private void Use(Hotkey hotkey)
        {
            var previous = Settings.FixHotkey;
            Settings.FixHotkey = hotkey;
            Settings.Shortcut = true;
            App.Instance.Hotkeys.Apply();
            if (!App.Instance.Hotkeys.Registered)
            {
                // Windows or another app already owns it: keep the old one.
                Settings.FixHotkey = previous;
                App.Instance.Hotkeys.Apply();
                Settings.Save();
                Refresh();
                ShowMessage(Loc.F("ShortcutTakenTryAnother", hotkey.ToString().Replace("+", " + ")), ok: false);
                return;
            }
            Settings.Save();
            Refresh();
            ShowMessage(Loc.T("ShortcutSaved"), ok: true);
        }

        private void ShowMessage(string text, bool ok)
        {
            Message.Text = text;
            Message.Foreground = (Brush)FindResource(ok ? "Success" : "Warning");
            Message.Visibility = Visibility.Visible;
        }

        public void Refresh()
        {
            _loading = true;
            Enabled.IsChecked = Settings.Shortcut;
            _loading = false;

            Keys.Children.Clear();
            foreach (var part in Settings.FixHotkey.Parts)
                Keys.Children.Add(new Border
                {
                    Style = (Style)FindResource("KeyCap"),
                    Padding = new Thickness(12, 5, 12, 7),
                    Child = new TextBlock { Text = part, FontSize = 13.5, FontFamily = App.UiFont },
                });
            Recorder.Opacity = Settings.Shortcut ? 1 : 0.5;
            ResetButton.Visibility = Settings.FixHotkey.Equals(Hotkey.Default) ? Visibility.Collapsed : Visibility.Visible;
            if (Settings.Shortcut && !App.Instance.Hotkeys.Registered && !_recording)
                ShowMessage(Loc.F("StatusShortcutTakenDetail", Settings.FixHotkey.ToString().Replace("+", " + ")), ok: false);
        }
    }
}
