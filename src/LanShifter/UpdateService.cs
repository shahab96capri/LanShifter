using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using LanShifter.Update;

namespace LanShifter
{
    /// <summary>
    /// The app's side of updating: checks GitHub, downloads and verifies the package, then hands over to
    /// LanShifter.Updater.exe and closes. All network work runs off the UI thread; state changes are
    /// raised on the UI thread through <see cref="Changed"/>.
    /// </summary>
    internal sealed class UpdateService
    {
        public static readonly SemVersion CurrentVersion = ReadCurrentVersion();
        public static readonly string WorkDir = Path.Combine(Diagnostics.LocalFolder, "Updates");
        public static readonly string InstallDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

        private static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(24);
        private readonly Settings _settings;
        private CancellationTokenSource _cts;

        public UpdateService(Settings settings) => _settings = settings;

        public event Action Changed;

        public UpdateStage Stage { get; private set; } = UpdateStage.Idle;
        public GitHubRelease Latest { get; private set; }
        public double Progress { get; private set; }
        public long Received { get; private set; }
        public long Total { get; private set; }

        /// <summary>Plain-language reason for the last failure, in the interface language.</summary>
        public string Error { get; private set; }

        /// <summary>The result the updater left behind after the last restart, if any.</summary>
        public string Completed { get; private set; }

        public bool Busy => Stage == UpdateStage.Checking || Stage == UpdateStage.Downloading || Stage == UpdateStage.Verifying || Stage == UpdateStage.Installing;
        public bool UpdateAvailable => Latest != null && Latest.Version > CurrentVersion;
        public DateTime? LastCheck => _settings.LastUpdateCheck;

        private static SemVersion ReadCurrentVersion()
        {
            var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (SemVersion.TryParse(info, out var v))
                return v;
            var asm = Assembly.GetExecutingAssembly().GetName().Version;
            return new SemVersion(asm.Major, asm.Minor, Math.Max(0, asm.Build));
        }

        /// <summary>Runs at startup: confirms a just-installed version is running and picks up the updater's result.</summary>
        public void OnStartup()
        {
            UpdateHandoff.ConfirmStarted(WorkDir, CurrentVersion.ToString());
            try
            {
                var result = UpdateHandoff.ReadResult(WorkDir);
                if (result == null)
                    return;
                File.Delete(Path.Combine(WorkDir, UpdateHandoff.ResultFile));
                result.TryGetValue("status", out var status);
                result.TryGetValue("to", out var to);
                result.TryGetValue("from", out var from);
                result.TryGetValue("message", out var message);
                if (status == "ok")
                {
                    Stage = UpdateStage.Completed;
                    Completed = to;
                }
                else
                {
                    Stage = UpdateStage.Failed;
                    Error = Loc.F("UpdateFailedDetail", to, string.IsNullOrEmpty(message) ? Loc.T("UpdateErrorInstallFailed") : message);
                }
                Diagnostics.Log($"Update {from} -> {to}: {status} {message}");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Diagnostics.Log("Couldn't read the update result: " + e.Message);
            }
        }

        /// <summary>Checks quietly once a day, a little after startup, when the person allows it.</summary>
        public async void ScheduleAutoCheck()
        {
            if (!_settings.AutoCheckUpdates)
                return;
            if (_settings.LastUpdateCheck is DateTime last && DateTime.UtcNow - last < AutoCheckInterval)
                return;
            await Task.Delay(TimeSpan.FromSeconds(20));
            if (!Busy && _settings.AutoCheckUpdates)
                await CheckAsync(quiet: true);
        }

        public async Task CheckAsync(bool quiet = false)
        {
            if (Busy)
                return;
            Error = null;
            SetStage(UpdateStage.Checking);
            try
            {
                using (var client = new ReleaseClient(CurrentVersion.ToString()))
                {
                    var manager = new UpdateManager(client, CurrentVersion, WorkDir);
                    var check = await Task.Run(() => manager.CheckAsync(CancellationToken.None));
                    Latest = check.Latest;
                    _settings.LastUpdateCheck = DateTime.UtcNow;
                    _settings.Save();
                    SetStage(check.IsNewer ? UpdateStage.Available : UpdateStage.UpToDate);
                    if (check.IsNewer && quiet)
                        ((App)Application.Current).NotifyUpdateAvailable(check.Latest.Version.ToString());
                }
            }
            catch (UpdateException e)
            {
                Fail(e, quiet);
            }
            catch (Exception e)
            {
                Fail(new UpdateException(UpdateErrorKind.Network, e.Message, e), quiet);
            }
        }

        /// <summary>Checks if needed, then downloads, verifies, stages, starts the updater and closes LanShifter.</summary>
        public async Task InstallAsync()
        {
            if (Busy)
                return;
            if (!UpdateAvailable)
            {
                await CheckAsync();
                if (!UpdateAvailable)
                    return;
            }

            Error = null;
            _cts = new CancellationTokenSource();
            Progress = 0;
            SetStage(UpdateStage.Downloading);
            try
            {
                StagedUpdate staged;
                using (var client = new ReleaseClient(CurrentVersion.ToString()))
                {
                    var manager = new UpdateManager(client, CurrentVersion, WorkDir) { ReadExeVersion = ReadExeVersion };
                    var stage = new Progress<UpdateStage>(SetStage);
                    var progress = new Progress<DownloadProgress>(p =>
                    {
                        Progress = p.Fraction;
                        Received = p.Received;
                        Total = p.Total;
                        Changed?.Invoke();
                    });
                    var release = Latest;
                    var token = _cts.Token;
                    staged = await Task.Run(() => manager.PrepareAsync(release, stage, progress, token));
                }

                string signatureProblem = await Task.Run(() =>
                    Authenticode.CheckUpdate(Path.Combine(InstallDir, UpdateSource.AppExe), Path.Combine(staged.StagingDir, UpdateSource.AppExe)));
                if (signatureProblem != null)
                    throw new UpdateException(UpdateErrorKind.Signature, signatureProblem);

                SetStage(UpdateStage.Installing);
                LaunchUpdater(staged);
            }
            catch (UpdateException e)
            {
                Fail(e, quiet: false);
            }
            catch (Exception e)
            {
                Fail(new UpdateException(UpdateErrorKind.InstallFailed, e.Message, e), quiet: false);
            }
        }

        public void Cancel() => _cts?.Cancel();

        /// <summary>Puts the service into a given state with sample data, for the interface previews (--render-ui).</summary>
        internal void Preview(UpdateStage stage, GitHubRelease latest, double progress)
        {
            Latest = latest;
            Progress = progress;
            Total = 2_400_000;
            Received = (long)(Total * progress);
            Error = stage == UpdateStage.Failed ? Loc.T("UpdateErrorNetwork") : null;
            _settings.LastUpdateCheck = DateTime.UtcNow.AddMinutes(-5);
            SetStage(stage);
        }

        private static SemVersion ReadExeVersion(string exe)
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            return SemVersion.TryParse(info.ProductVersion, out var v) ? v
                 : SemVersion.TryParse(info.FileVersion, out v) ? v : null;
        }

        private void LaunchUpdater(StagedUpdate staged)
        {
            // Run the updater from a copy outside the app folder, so the folder's own copy can be replaced too.
            // Prefer the installed (already trusted) updater; fall back to the verified new one.
            string runner = Path.Combine(WorkDir, "runner");
            if (Directory.Exists(runner))
                Directory.Delete(runner, true);
            Directory.CreateDirectory(runner);
            string source = File.Exists(Path.Combine(InstallDir, UpdateSource.UpdaterExe)) ? InstallDir : staged.StagingDir;
            File.Copy(Path.Combine(source, UpdateSource.UpdaterExe), Path.Combine(runner, UpdateSource.UpdaterExe));
            string config = Path.Combine(source, UpdateSource.UpdaterExe + ".config");
            if (File.Exists(config))
                File.Copy(config, Path.Combine(runner, UpdateSource.UpdaterExe + ".config"));

            bool needsAdmin = !CanWrite(InstallDir);
            var psi = new ProcessStartInfo(Path.Combine(runner, UpdateSource.UpdaterExe))
            {
                Arguments = string.Join(" ",
                    Arg("target", InstallDir), Arg("staging", staged.StagingDir), Arg("backup", Path.Combine(WorkDir, "backup")),
                    Arg("work", WorkDir), Arg("pid", Process.GetCurrentProcess().Id.ToString()),
                    Arg("from", CurrentVersion.ToString()), Arg("to", staged.Release.Version.ToString()),
                    needsAdmin ? Arg("unelevate", "1") : ""),
                UseShellExecute = needsAdmin,
                WorkingDirectory = runner,
            };
            if (needsAdmin)
                psi.Verb = "runas"; // the app folder needs administrator rights to change (e.g. Program Files)

            try
            {
                Process.Start(psi);
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                throw new UpdateException(UpdateErrorKind.AccessDenied, Loc.T("UpdateErrorAdminDeclined"), e);
            }
            Diagnostics.Log($"Started the updater: {CurrentVersion} -> {staged.Release.Version} (admin: {needsAdmin}).");
            Application.Current.Shutdown();
        }

        private static string Arg(string name, string value) => "--" + name + " \"" + value.TrimEnd('\\') + "\"";

        private static bool CanWrite(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".lanshifter-write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Fail(UpdateException e, bool quiet)
        {
            Diagnostics.Log($"Update {e.Kind}: {e.Message}");
            if (quiet)
            {
                // A background check that fails says nothing; the Updates page shows the last state.
                SetStage(UpdateAvailable ? UpdateStage.Available : UpdateStage.Idle);
                return;
            }
            Error = Describe(e);
            SetStage(UpdateStage.Failed);
        }

        public static string Describe(UpdateException e)
        {
            switch (e.Kind)
            {
                case UpdateErrorKind.Network: return Loc.T("UpdateErrorNetwork");
                case UpdateErrorKind.RateLimited: return Loc.T("UpdateErrorRateLimited");
                case UpdateErrorKind.Interrupted: return Loc.T("UpdateErrorInterrupted");
                case UpdateErrorKind.NoPackage: return Loc.T("UpdateErrorNoPackage");
                case UpdateErrorKind.NoChecksum: return Loc.T("UpdateErrorNoChecksum");
                case UpdateErrorKind.ChecksumMismatch: return Loc.T("UpdateErrorChecksum");
                case UpdateErrorKind.UntrustedSource: return Loc.T("UpdateErrorUntrusted");
                case UpdateErrorKind.InvalidPackage: return Loc.T("UpdateErrorInvalidPackage");
                case UpdateErrorKind.Signature: return Loc.T("UpdateErrorSignature");
                case UpdateErrorKind.AccessDenied: return Loc.T("UpdateErrorAdminDeclined");
                case UpdateErrorKind.Cancelled: return Loc.T("UpdateErrorCancelled");
                case UpdateErrorKind.NoRelease: return Loc.T("UpdateUpToDate");
                default: return Loc.T("UpdateErrorInstallFailed");
            }
        }

        private void SetStage(UpdateStage stage)
        {
            Stage = stage;
            Changed?.Invoke();
        }
    }
}
