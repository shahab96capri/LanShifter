using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace LanShifter
{
    /// <summary>The person's choices, kept in %APPDATA%\LanShifter\settings.ini.</summary>
    internal sealed class Settings
    {
        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LanShifter");
        private static readonly string FilePath = Path.Combine(Folder, "settings.ini");
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public double? Left { get; set; }
        public double? Top { get; set; }
        public bool SwitchKeyboard { get; set; } = true;
        public bool Shortcut { get; set; } = true;
        public bool KeyVisible { get; set; } = true;
        public bool FirstRun { get; set; } = true;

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
                s.Shortcut = Flag(values, "Shortcut", true);
                s.KeyVisible = Flag(values, "KeyVisible", true);
                s.FirstRun = Flag(values, "FirstRun", true);
            }
            catch (Exception)
            {
                // A damaged settings file should never stop the app; defaults are fine.
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var inv = CultureInfo.InvariantCulture;
                File.WriteAllLines(FilePath, new[]
                {
                    "Left=" + (Left?.ToString(inv) ?? ""),
                    "Top=" + (Top?.ToString(inv) ?? ""),
                    "SwitchKeyboard=" + SwitchKeyboard,
                    "Shortcut=" + Shortcut,
                    "KeyVisible=" + KeyVisible,
                    "FirstRun=" + FirstRun,
                });
            }
            catch (Exception)
            {
            }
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
