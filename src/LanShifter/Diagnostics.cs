using System;
using System.IO;

namespace LanShifter
{
    /// <summary>A small log in %LOCALAPPDATA%\LanShifter\lanshifter.log for problems that shouldn't interrupt the person.</summary>
    internal static class Diagnostics
    {
        private static readonly object Gate = new object();
        public static readonly string LocalFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LanShifter");
        private static readonly string LogPath = Path.Combine(LocalFolder, "lanshifter.log");

        public static void Log(string message)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(LocalFolder);
                    var info = new FileInfo(LogPath);
                    if (info.Exists && info.Length > 512 * 1024)
                        File.Delete(LogPath);
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
                }
                catch (Exception)
                {
                    // Logging must never take the app down.
                }
            }
        }
    }
}
