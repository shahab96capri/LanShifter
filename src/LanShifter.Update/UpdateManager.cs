using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LanShifter.Update
{
    public enum UpdateStage
    {
        Idle,
        Checking,
        UpToDate,
        Available,
        Downloading,
        Verifying,
        Installing,
        Completed,
        Failed,
    }

    public sealed class UpdateCheck
    {
        public SemVersion Current { get; set; }
        public GitHubRelease Latest { get; set; }
        public bool IsNewer => Latest != null && Latest.Version > Current;
    }

    /// <summary>A verified update unpacked into a staging folder, ready for the updater to install.</summary>
    public sealed class StagedUpdate
    {
        public GitHubRelease Release { get; set; }
        public string PackagePath { get; set; }
        public string StagingDir { get; set; }
    }

    /// <summary>
    /// Check, download, verify and stage. Installing is left to LanShifter.Updater.exe, which runs after the
    /// app has closed. All files live under the work folder (%LOCALAPPDATA%\LanShifter\Updates), never next
    /// to the running app.
    /// </summary>
    public sealed class UpdateManager
    {
        private readonly ReleaseClient _client;

        public UpdateManager(ReleaseClient client, SemVersion current, string workDir)
        {
            _client = client;
            Current = current;
            WorkDir = workDir;
        }

        public SemVersion Current { get; }
        public string WorkDir { get; }
        public string DownloadsDir => Path.Combine(WorkDir, "downloads");
        public string StagingDir => Path.Combine(WorkDir, "staging");
        public string BackupDir => Path.Combine(WorkDir, "backup");

        public bool IncludePreReleases { get; set; }

        /// <summary>Optional: reads the version stamped on a staged LanShifter.exe, to confirm it matches the release.</summary>
        public Func<string, SemVersion> ReadExeVersion { get; set; }

        public async Task<UpdateCheck> CheckAsync(CancellationToken ct)
        {
            var latest = await _client.GetLatestAsync(IncludePreReleases, ct).ConfigureAwait(false);
            return new UpdateCheck { Current = Current, Latest = latest };
        }

        public async Task<StagedUpdate> PrepareAsync(GitHubRelease release, IProgress<UpdateStage> stage, IProgress<DownloadProgress> progress, CancellationToken ct)
        {
            if (release == null || !(release.Version > Current))
                throw new UpdateException(UpdateErrorKind.NoRelease, "There is no newer version to install.");

            var plan = PackageSelector.Select(release);
            Directory.CreateDirectory(DownloadsDir);
            RemoveOtherDownloads(plan.Package.Name);

            stage?.Report(UpdateStage.Downloading);
            string checksumText = await _client.DownloadTextAsync(plan.Checksum, ct).ConfigureAwait(false);
            string expected = Checksums.ExpectedHash(checksumText, plan.Package.Name);
            if (expected == null)
                throw new UpdateException(UpdateErrorKind.NoChecksum, $"{plan.Checksum.Name} doesn't list a SHA-256 for {plan.Package.Name}.");
            if (!string.IsNullOrEmpty(plan.Package.Digest) && plan.Package.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(plan.Package.Digest.Substring(7), expected, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException(UpdateErrorKind.ChecksumMismatch, "GitHub's record of the package doesn't match the checksum file published with it.");

            string packagePath = Path.Combine(DownloadsDir, plan.Package.Name);
            await _client.DownloadFileAsync(plan.Package, packagePath, progress, ct).ConfigureAwait(false);

            stage?.Report(UpdateStage.Verifying);
            try
            {
                Checksums.Verify(packagePath, expected);
                PackageExtractor.Extract(packagePath, StagingDir);
                if (ReadExeVersion != null)
                {
                    var stamped = ReadExeVersion(Path.Combine(StagingDir, UpdateSource.AppExe));
                    if (stamped == null || stamped.CompareTo(new SemVersion(release.Version.Major, release.Version.Minor, release.Version.Patch)) != 0)
                        throw new UpdateException(UpdateErrorKind.InvalidPackage,
                            $"The package's LanShifter.exe is version {stamped?.ToString() ?? "unknown"}, not {release.Version}.");
                }
            }
            catch (UpdateException)
            {
                TryDeleteFile(packagePath);
                TryDeleteDir(StagingDir);
                throw;
            }

            return new StagedUpdate { Release = release, PackagePath = packagePath, StagingDir = StagingDir };
        }

        /// <summary>Removes leftovers of earlier attempts for other versions (finished or partial downloads).</summary>
        private void RemoveOtherDownloads(string keep)
        {
            foreach (var file in Directory.GetFiles(DownloadsDir))
            {
                string name = Path.GetFileName(file);
                if (!name.StartsWith(keep, StringComparison.OrdinalIgnoreCase))
                    TryDeleteFile(file);
            }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void TryDeleteDir(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
