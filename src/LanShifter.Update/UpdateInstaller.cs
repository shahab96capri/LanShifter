using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace LanShifter.Update
{
    /// <summary>
    /// Replaces the app's files with the staged new version, all or nothing.
    ///
    /// 1. The current versions of the files that will change are copied to the backup folder.
    /// 2. Every new file is copied next to its target as "name.lsnew" (nothing is replaced yet).
    /// 3. Each target is renamed to "name.lsold" and its ".lsnew" renamed into place. Renames on one volume
    ///    are atomic, so a file is always either the old or the new version, never half written.
    /// 4. Every installed file is checked against the staged copy (SHA-256).
    /// 5. The ".lsold" files are removed.
    /// If any step fails, every rename is undone and the temporary files removed, which leaves the previous
    /// version exactly as it was.
    ///
    /// Files that are not part of the package are never touched, and user data names (settings, dictionary,
    /// history) are never written even if a package contained them.
    /// </summary>
    public sealed class UpdateInstaller
    {
        private const string NewSuffix = ".lsnew";
        private const string OldSuffix = ".lsold";
        public const string BackupManifest = "backup-manifest.txt";

        private static readonly string[] UserDataNames = { "settings.ini", "dictionary.txt", "history.tsv", "user.config" };

        private readonly Action<string> _log;

        public UpdateInstaller(Action<string> log = null) => _log = log ?? (_ => { });

        /// <summary>Test hook: called before each file is swapped into place, with its relative path.</summary>
        public Action<string> BeforeSwap { get; set; }

        public static bool IsUserData(string relative)
        {
            string name = Path.GetFileName(relative);
            return UserDataNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                || name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Lists the files of a staged version, relative to its folder.</summary>
        public static List<string> FilesIn(string dir) =>
            Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                     .Select(f => f.Substring(dir.TrimEnd(Path.DirectorySeparatorChar).Length + 1))
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                     .ToList();

        /// <summary>
        /// Installs the files of <paramref name="stagingDir"/> into <paramref name="targetDir"/>. When
        /// <paramref name="backupDir"/> is given, the replaced files are kept there with a manifest.
        /// Returns the relative paths installed.
        /// </summary>
        public List<string> Install(string stagingDir, string targetDir, string backupDir, string previousVersion = "")
        {
            stagingDir = Path.GetFullPath(stagingDir);
            targetDir = Path.GetFullPath(targetDir);
            if (!File.Exists(Path.Combine(stagingDir, UpdateSource.AppExe)))
                throw new UpdateException(UpdateErrorKind.InvalidPackage, "The staged update has no LanShifter.exe.");
            if (!Directory.Exists(targetDir))
                throw new UpdateException(UpdateErrorKind.InstallFailed, $"The LanShifter folder \"{targetDir}\" no longer exists.");

            var files = FilesIn(stagingDir).Where(f => !IsUserData(f)).ToList();
            foreach (var skipped in FilesIn(stagingDir).Where(IsUserData))
                _log($"Skipped {skipped}: user data is never overwritten.");

            WaitUntilWritable(targetDir, files);

            if (backupDir != null)
                Backup(targetDir, backupDir, files, previousVersion);

            var createdDirs = new List<string>();
            var staged = new List<string>();     // ".lsnew" written
            var swapped = new List<(string Rel, bool HadOld)>();
            try
            {
                foreach (var rel in files)
                {
                    string target = Path.Combine(targetDir, rel);
                    EnsureDirectory(Path.GetDirectoryName(target), targetDir, createdDirs);
                    File.Copy(Path.Combine(stagingDir, rel), target + NewSuffix, true);
                    staged.Add(rel);
                }
                _log($"Staged {staged.Count} files next to the app.");

                foreach (var rel in files)
                {
                    BeforeSwap?.Invoke(rel);
                    string target = Path.Combine(targetDir, rel);
                    bool hadOld = File.Exists(target);
                    if (hadOld)
                    {
                        if (File.Exists(target + OldSuffix))
                            File.Delete(target + OldSuffix);
                        File.Move(target, target + OldSuffix);
                    }
                    swapped.Add((rel, hadOld));
                    File.Move(target + NewSuffix, target);
                }

                foreach (var rel in files)
                {
                    if (Checksums.Sha256OfFile(Path.Combine(targetDir, rel)) != Checksums.Sha256OfFile(Path.Combine(stagingDir, rel)))
                        throw new UpdateException(UpdateErrorKind.InstallFailed, $"{rel} didn't match the update after it was copied.");
                }
            }
            catch (Exception e)
            {
                _log("Install failed, restoring the previous version: " + e.Message);
                Undo(targetDir, staged, swapped, createdDirs);
                if (e is UpdateException)
                    throw;
                if (e is UnauthorizedAccessException)
                    throw new UpdateException(UpdateErrorKind.AccessDenied, "Windows didn't allow LanShifter's files to be replaced.", e);
                throw new UpdateException(UpdateErrorKind.InstallFailed, "The new files could not be installed: " + e.Message, e);
            }

            foreach (var (rel, hadOld) in swapped)
            {
                if (!hadOld)
                    continue;
                try { File.Delete(Path.Combine(targetDir, rel) + OldSuffix); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _log($"Couldn't remove {rel}{OldSuffix}: {e.Message}"); }
            }
            _log($"Installed {files.Count} files.");
            return files;
        }

        /// <summary>
        /// Puts the backed-up version back (after a new version failed to start). Files that the failed version
        /// added and that the backup doesn't have are removed; everything else in the folder stays.
        /// </summary>
        public void Restore(string backupDir, string targetDir, IEnumerable<string> installedByUpdate)
        {
            if (!File.Exists(Path.Combine(backupDir, BackupManifest)))
                throw new UpdateException(UpdateErrorKind.InstallFailed, "There is no backup of the previous version to restore.");
            var backedUp = new HashSet<string>(File.ReadAllLines(Path.Combine(backupDir, BackupManifest)).Skip(1).Where(l => l.Length > 0),
                                               StringComparer.OrdinalIgnoreCase);
            var staging = Path.Combine(Path.GetTempPath(), "LanShifter-restore-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                foreach (var rel in backedUp)
                {
                    string dest = Path.Combine(staging, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(Path.Combine(backupDir, rel), dest);
                }
                Install(staging, targetDir, backupDir: null);
                foreach (var rel in installedByUpdate.Where(r => !backedUp.Contains(r) && !IsUserData(r)))
                {
                    string path = Path.Combine(targetDir, rel);
                    if (File.Exists(path))
                        File.Delete(path);
                }
                _log("Restored the previous version from the backup.");
            }
            finally
            {
                try { Directory.Delete(staging, true); } catch (Exception) { }
            }
        }

        private void Backup(string targetDir, string backupDir, List<string> files, string previousVersion)
        {
            try
            {
                if (Directory.Exists(backupDir))
                    Directory.Delete(backupDir, true);
                Directory.CreateDirectory(backupDir);
                var saved = new List<string>();
                foreach (var rel in files)
                {
                    string source = Path.Combine(targetDir, rel);
                    if (!File.Exists(source))
                        continue;
                    string dest = Path.Combine(backupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(source, dest, true);
                    saved.Add(rel);
                }
                File.WriteAllLines(Path.Combine(backupDir, BackupManifest), new[] { previousVersion ?? "" }.Concat(saved));
                _log($"Backed up {saved.Count} files of version {previousVersion} to {backupDir}.");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new UpdateException(UpdateErrorKind.InstallFailed, "The current version could not be backed up, so nothing was changed: " + e.Message, e);
            }
        }

        private void Undo(string targetDir, List<string> staged, List<(string Rel, bool HadOld)> swapped, List<string> createdDirs)
        {
            for (int i = swapped.Count - 1; i >= 0; i--)
            {
                var (rel, hadOld) = swapped[i];
                string target = Path.Combine(targetDir, rel);
                try
                {
                    if (File.Exists(target))
                        File.Delete(target);
                    if (hadOld && File.Exists(target + OldSuffix))
                        File.Move(target + OldSuffix, target);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    _log($"Couldn't put back {rel}: {e.Message}");
                }
            }
            foreach (var rel in staged)
            {
                try
                {
                    string temp = Path.Combine(targetDir, rel) + NewSuffix;
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _log($"Couldn't remove {rel}{NewSuffix}: {e.Message}"); }
            }
            for (int i = createdDirs.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (Directory.Exists(createdDirs[i]) && !Directory.EnumerateFileSystemEntries(createdDirs[i]).Any())
                        Directory.Delete(createdDirs[i]);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
        }

        private static void EnsureDirectory(string dir, string root, List<string> created)
        {
            if (Directory.Exists(dir))
                return;
            var missing = new Stack<string>();
            for (string d = dir; d != null && d.Length > root.Length && !Directory.Exists(d); d = Path.GetDirectoryName(d))
                missing.Push(d);
            while (missing.Count > 0)
            {
                string d = missing.Pop();
                Directory.CreateDirectory(d);
                created.Add(d);
            }
        }

        /// <summary>Waits (up to about 15 seconds) until the files to replace are no longer held open by the closing app.</summary>
        private void WaitUntilWritable(string targetDir, List<string> files)
        {
            for (int attempt = 0; ; attempt++)
            {
                string locked = null;
                foreach (var rel in files)
                {
                    string path = Path.Combine(targetDir, rel);
                    if (!File.Exists(path))
                        continue;
                    try
                    {
                        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        throw new UpdateException(UpdateErrorKind.AccessDenied, $"Windows doesn't allow changing {rel} in {targetDir}.", e);
                    }
                    catch (IOException)
                    {
                        locked = rel;
                        break;
                    }
                }
                if (locked == null)
                    return;
                if (attempt >= 60)
                    throw new UpdateException(UpdateErrorKind.InstallFailed, $"{locked} is still in use, so the update couldn't replace it.");
                Thread.Sleep(250);
            }
        }
    }
}
