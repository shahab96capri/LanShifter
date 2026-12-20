using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LanShifter.Update
{
    /// <summary>
    /// The files LanShifter and its updater use to talk across the restart, all in the update work folder:
    /// result.txt (how the last update went) and expect-start.txt / started.txt (the new version saying it runs).
    /// </summary>
    public static class UpdateHandoff
    {
        public const string ResultFile = "result.txt";
        public const string ExpectStartFile = "expect-start.txt";
        public const string StartedFile = "started.txt";
        public const string LogFile = "updater.log";

        public static void WriteResult(string workDir, bool ok, string from, string to, string message)
        {
            Directory.CreateDirectory(workDir);
            File.WriteAllLines(Path.Combine(workDir, ResultFile), new[]
            {
                "status=" + (ok ? "ok" : "failed"),
                "from=" + from,
                "to=" + to,
                "time=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                "message=" + (message ?? "").Replace("\r", " ").Replace("\n", " "),
            });
        }

        public static Dictionary<string, string> ReadResult(string workDir)
        {
            string path = Path.Combine(workDir, ResultFile);
            if (!File.Exists(path))
                return null;
            return File.ReadAllLines(path)
                       .Select(l => l.Split(new[] { '=' }, 2))
                       .Where(p => p.Length == 2)
                       .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
                       .ToDictionary(g => g.Key, g => g.Last()[1].Trim(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Called by LanShifter once it has started: confirms to a waiting updater that the new version runs.</summary>
        public static void ConfirmStarted(string workDir, string version)
        {
            try
            {
                string expect = Path.Combine(workDir, ExpectStartFile);
                if (!File.Exists(expect))
                    return;
                File.WriteAllText(Path.Combine(workDir, StartedFile), version);
                File.Delete(expect);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
