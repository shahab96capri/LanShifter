using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LanShifter
{
    internal sealed class HistoryEntry
    {
        public DateTime Time { get; set; }
        public string Original { get; set; }
        public string Fixed { get; set; }
        public string From { get; set; }
        public string To { get; set; }
    }

    /// <summary>
    /// The person's recent corrections, newest first, kept in %APPDATA%\LanShifter\history.tsv
    /// (only while "Keep correction history" is on). At most 500 entries.
    /// </summary>
    internal sealed class History
    {
        public const int MaxEntries = 500;
        private const int MaxTextLength = 2000;
        private readonly string _path;
        private readonly List<HistoryEntry> _entries = new List<HistoryEntry>();

        public History(string folder)
        {
            _path = Path.Combine(folder, "history.tsv");
            Load();
        }

        public event Action Changed;

        public IReadOnlyList<HistoryEntry> Entries => _entries;

        public int CountToday => _entries.Count(e => e.Time.ToLocalTime().Date == DateTime.Now.Date);

        public void Add(HistoryEntry entry)
        {
            entry.Original = Clip(entry.Original);
            entry.Fixed = Clip(entry.Fixed);
            _entries.Insert(0, entry);
            if (_entries.Count > MaxEntries)
                _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
            Save();
        }

        public void Remove(HistoryEntry entry)
        {
            if (_entries.Remove(entry))
                Save();
        }

        public void Clear()
        {
            _entries.Clear();
            Save();
        }

        private static string Clip(string s)
        {
            s = s ?? "";
            return s.Length > MaxTextLength ? s.Substring(0, MaxTextLength) : s;
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path))
                    return;
                foreach (var line in File.ReadLines(_path, Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    if (p.Length < 5 || !DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t))
                        continue;
                    _entries.Add(new HistoryEntry { Time = t.ToUniversalTime(), Original = Unescape(p[1]), Fixed = Unescape(p[2]), From = p[3], To = p[4] });
                    if (_entries.Count >= MaxEntries)
                        break;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Diagnostics.Log("Couldn't read history: " + e.Message);
            }
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllLines(_path, _entries.Select(e => string.Join("\t",
                    e.Time.ToString("o", CultureInfo.InvariantCulture), Escape(e.Original), Escape(e.Fixed), Escape(e.From), Escape(e.To))), new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Diagnostics.Log("Couldn't save history: " + e.Message);
            }
            Changed?.Invoke();
        }

        private static string Escape(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

        private static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 't' ? '\t' : n == 'r' ? '\r' : n == 'n' ? '\n' : n);
                }
                else
                {
                    sb.Append(s[i]);
                }
            }
            return sb.ToString();
        }
    }
}
