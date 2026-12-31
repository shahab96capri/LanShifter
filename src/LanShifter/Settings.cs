using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace LanShifter
{
    /// <summary>The person's choices, kept in %APPDATA%\LanShifter\settings.ini (never in the app folder, so updates can't touch it).</summary>
    internal sealed class Settings
    {
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LanShifter");
        private static readonly string FilePath = Path.Combine(Folder, "settings.ini");
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public event Action Changed;

        public double? Left { get; set; }
        public double? Top { get; set; }
        public bool SwitchKeyboard { get; set; } = true;
        public bool AutoFix { get; set; } = true;

        /// <summary>How long typing must stop before the sentence is checked (300 to 3000 ms).</summary>
        public int PauseMs { get; set; } = 900;
        public bool Shortcut { get; set; } = true;
        public Hotkey FixHotkey { get; set; } = Hotkey.Default;
        public bool KeyVisible { get; set; } = true;
        public bool FirstRun { get; set; } = true;

        /// <summary>"en" or "fa". Defaults to Persian when Windows itself is in Persian.</summary>
        public string UiLanguage { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fa" ? "fa" : "en";

        /// <summary>How opaque the floating widget is while the mouse is away from it (0.35 to 1).</summary>
        public double WidgetOpacity { get; set; } = 1.0;

        public bool AutoCheckUpdates { get; set; } = true;
        public DateTime? LastUpdateCheck { get; set; }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath))
                    return s;
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0)
                        values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                s.Left = Num(values, "Left");
                s.Top = Num(values, "Top");
                s.SwitchKeyboard = Flag(values, "SwitchKeyboard", true);
                s.AutoFix = Flag(values, "AutoFix", true);
                if (values.TryGetValue("PauseMs", out var pause) && int.TryParse(pause, out var ms))
                    s.PauseMs = Math.Max(300, Math.Min(3000, ms));
                s.Shortcut = Flag(values, "Shortcut", true);
                s.FixHotkey = values.TryGetValue("FixHotkey", out var hk) && Hotkey.TryParse(hk, out var parsed) ? parsed : Hotkey.Default;
                s.KeyVisible = Flag(values, "KeyVisible", true);
                s.FirstRun = Flag(values, "FirstRun", true);
                if (values.TryGetValue("UiLanguage", out var lang) && (lang == "en" || lang == "fa"))
                    s.UiLanguage = lang;
                s.WidgetOpacity = Math.Max(0.35, Math.Min(1.0, Num(values, "WidgetOpacity") ?? 1.0));
                s.AutoCheckUpdates = Flag(values, "AutoCheckUpdates", true);
                if (values.TryGetValue("LastUpdateCheck", out var last) &&
                    DateTime.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when))
                    s.LastUpdateCheck = when.ToUniversalTime();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // A damaged or locked settings file should never stop the app; defaults are fine.
                Diagnostics.Log("Couldn't read settings: " + e.Message);
            }
            return s;
        }

        /// <summary>False for the interface previews, which must never write the person's settings.</summary>
        public bool Persist { get; set; } = true;

        public void Save()
        {
            if (!Persist)
            {
                Changed?.Invoke();
                return;
            }
            try
            {
                Directory.CreateDirectory(Folder);
                var inv = CultureInfo.InvariantCulture;
                string temp = FilePath + ".tmp";
                File.WriteAllLines(temp, new[]
                {
                    "Left=" + (Left?.ToString(inv) ?? ""),
                    "Top=" + (Top?.ToString(inv) ?? ""),
                    "SwitchKeyboard=" + SwitchKeyboard,
                    "AutoFix=" + AutoFix,
                    "PauseMs=" + PauseMs,
                    "Shortcut=" + Shortcut,
                    "FixHotkey=" + FixHotkey,
                    "KeyVisible=" + KeyVisible,
                    "FirstRun=" + FirstRun,
                    "UiLanguage=" + UiLanguage,
                    "WidgetOpacity=" + WidgetOpacity.ToString("0.##", inv),
                    "AutoCheckUpdates=" + AutoCheckUpdates,
                    "LastUpdateCheck=" + (LastUpdateCheck?.ToString("o", inv) ?? ""),
                });
                // Replace in one step so a crash mid-write can't leave half a settings file.
                try
                {
                    if (File.Exists(FilePath))
                        File.Replace(temp, FilePath, null);
                    else
                        File.Move(temp, FilePath);
                }
                catch (IOException)
                {
                    // Some file systems can't replace atomically; fall back to a plain copy.
                    File.Copy(temp, FilePath, true);
                    File.Delete(temp);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Diagnostics.Log("Couldn't save settings: " + e.Message);
            }
            Changed?.Invoke();
        }

        public static bool StartsWithWindows
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key?.GetValue("LanShifter") is string;
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value)
                        key.SetValue("LanShifter", "\"" + System.Reflection.Assembly.GetEntryAssembly().Location + "\"");
                    else
                        key.DeleteValue("LanShifter", false);
                }
            }
        }

        private static double? Num(Dictionary<string, string> v, string k) =>
            v.TryGetValue(k, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null;

        private static bool Flag(Dictionary<string, string> v, string k, bool def) =>
            v.TryGetValue(k, out var s) && bool.TryParse(s, out var b) ? b : def;
    }
}
