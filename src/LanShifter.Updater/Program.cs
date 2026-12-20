using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using LanShifter.Update;

namespace LanShifter.Updater
{
    /// <summary>
    /// LanShifter.Updater.exe --target &lt;app folder&gt; --staging &lt;verified new files&gt; --backup &lt;folder&gt;
    ///                        --work &lt;update folder&gt; --pid &lt;LanShifter's process id&gt; --from &lt;version&gt; --to &lt;version&gt;
    ///                        [--unelevate 1]   (started as administrator: restart LanShifter as the signed-in user)
    /// </summary>
    internal static class Program
    {
        private static StreamWriter _log;

        [STAThread]
        private static int Main(string[] args)
        {
            var a = ParseArgs(args);
            string target = Get(a, "target"), staging = Get(a, "staging"), backup = Get(a, "backup"), work = Get(a, "work");
            string from = Get(a, "from") ?? "", to = Get(a, "to") ?? "";
            if (target == null || staging == null || backup == null || work == null)
                return 2;

            try
            {
                Directory.CreateDirectory(work);
                _log = new StreamWriter(Path.Combine(work, UpdateHandoff.LogFile), append: true) { AutoFlush = true };
            }
            catch (Exception)
            {
                _log = null;
            }
            Log($"--- Updating LanShifter {from} to {to} in {target}");

            try
            {
                return Run(a, target, staging, backup, work, from, to);
            }
            catch (Exception e)
            {
                Log("Unexpected error: " + e);
                UpdateHandoff.WriteResult(work, false, from, to, e.Message);
                StartApp(target, Get(a, "unelevate") == "1");
                return 1;
            }
            finally
            {
                _log?.Dispose();
            }
        }

        private static int Run(Dictionary<string, string> a, string target, string staging, string backup, string work, string from, string to)
        {
            if (int.TryParse(Get(a, "pid"), out int pid) && !WaitForExit(pid, TimeSpan.FromSeconds(30)))
            {
                Log("LanShifter didn't close, so nothing was changed.");
                UpdateHandoff.WriteResult(work, false, from, to, "LanShifter didn't close in time, so nothing was changed.");
                return 1;
            }

            // LanShifter passes --unelevate 1 when it had to start the updater as administrator.
            bool elevated = Get(a, "unelevate") == "1" && IsElevated();
            var installer = new UpdateInstaller(Log);
            List<string> installed;
            try
            {
                installed = installer.Install(staging, target, backup, from);
            }
            catch (UpdateException e)
            {
                // Install() has already put every file back.
                Log("Install failed: " + e.Message);
                UpdateHandoff.WriteResult(work, false, from, to, e.Message);
                StartApp(target, elevated);
                return 1;
            }

            // Start the new version and wait for it to say it's running.
            string started = Path.Combine(work, UpdateHandoff.StartedFile);
            string expect = Path.Combine(work, UpdateHandoff.ExpectStartFile);
            TryDelete(started);
            File.WriteAllText(expect, to);
            var process = StartApp(target, elevated);
            if (WaitForStart(process, started, to, TimeSpan.FromSeconds(45)))
            {
                Log("The new version is running.");
                UpdateHandoff.WriteResult(work, true, from, to, "");
                TryDeleteDir(staging);
                TryDeleteDir(Path.Combine(work, "downloads"));
                return 0;
            }

            Log("The new version didn't start. Restoring " + from + ".");
            TryDelete(expect);
            try
            {
                if (process != null && !process.HasExited)
                    process.Kill();
            }
            catch (Exception e) { Log("Couldn't stop the new version: " + e.Message); }
            try
            {
                installer.Restore(backup, target, installed);
                UpdateHandoff.WriteResult(work, false, from, to, $"Version {to} didn't start, so {from} was restored.");
            }
            catch (Exception e)
            {
                Log("Restore failed: " + e);
                UpdateHandoff.WriteResult(work, false, from, to, $"Version {to} didn't start and the backup couldn't be restored: {e.Message}. The backup is in {backup}.");
            }
            StartApp(target, elevated);
            return 1;
        }

        private static bool WaitForExit(int pid, TimeSpan timeout)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                    return p.WaitForExit((int)timeout.TotalMilliseconds);
            }
            catch (ArgumentException)
            {
                return true; // already gone
            }
            catch (Exception e)
            {
                Log("Couldn't watch LanShifter's process: " + e.Message);
                Thread.Sleep(2000);
                return true;
            }
        }

        private static bool WaitForStart(Process process, string startedFile, string version, TimeSpan timeout)
        {
            var until = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < until)
            {
                try
                {
                    if (File.Exists(startedFile) && File.ReadAllText(startedFile).Trim() == version)
                        return true;
                }
                catch (IOException) { }
                try
                {
                    // Started directly (not through Explorer): an early exit means it crashed on start.
                    if (process != null && process.HasExited)
                        return File.Exists(startedFile);
                }
                catch (InvalidOperationException) { }
                Thread.Sleep(250);
            }
            return false;
        }

        /// <summary>
        /// Starts LanShifter. When the updater had to run as administrator, LanShifter is started through
        /// Explorer so it runs as the signed-in user again, not as administrator.
        /// </summary>
        private static Process StartApp(string target, bool elevated)
        {
            string exe = Path.Combine(target, UpdateSource.AppExe);
            try
            {
                if (elevated)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exe + "\"") { UseShellExecute = false });
                    return null;
                }
                return Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = target });
            }
            catch (Exception e)
            {
                Log("Couldn't start LanShifter: " + e.Message);
                return null;
            }
        }

        private static bool IsElevated()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static Dictionary<string, string> ParseArgs(string[] args)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i].StartsWith("--", StringComparison.Ordinal))
                    d[args[i].Substring(2)] = args[++i];
            return d;
        }

        private static string Get(Dictionary<string, string> d, string k) => d.TryGetValue(k, out var v) && v.Length > 0 ? v : null;

        private static void Log(string line)
        {
            try { _log?.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line); }
            catch (Exception) { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
        }

        private static void TryDeleteDir(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (Exception e) { Log($"Couldn't remove {path}: {e.Message}"); }
        }
    }
}
