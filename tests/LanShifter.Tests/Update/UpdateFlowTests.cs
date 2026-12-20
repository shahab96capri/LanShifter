using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    /// <summary>Check, download, verify and stage against a fake GitHub.</summary>
    public class UpdateFlowTests
    {
        private const string Latest = "https://api.github.com/repos/shahab96capri/LanShifter/releases/latest";
        private const string Storage = "https://release-assets.githubusercontent.com/github-production-release-asset/1/";

        private static readonly Dictionary<string, string> AppFiles = new Dictionary<string, string>
        {
            ["LanShifter.exe"] = "app v1.2.0",
            ["LanShifter.exe.config"] = "<configuration />",
            ["LanShifter.Updater.exe"] = "updater v1.2.0",
        };

        private sealed class Env : IDisposable
        {
            public readonly FakeGitHub GitHub = new FakeGitHub();
            public readonly TempDir Dir = new TempDir();
            public readonly ReleaseClient Client;
            public readonly UpdateManager Manager;
            public byte[] Package = FakeGitHub.Package(AppFiles);

            public Env(string current = "1.0.0")
            {
                Client = new ReleaseClient("1.0.0", GitHub) { StallTimeout = TimeSpan.FromSeconds(5) };
                Manager = new UpdateManager(Client, SemVersion.Parse(current), Dir.Sub("updates"));
            }

            public string PackageName => "LanShifter-v1.2.0-win.zip";

            /// <summary>Publishes v1.2.0 with its package and checksum, served through GitHub's storage redirect.</summary>
            public void Publish(string checksumOverride = null, bool withChecksum = true, bool supportRanges = true)
            {
                var assets = new List<(string, string, long)>
                {
                    (PackageName, FakeGitHub.AssetUrl("v1.2.0", PackageName), Package.Length),
                };
                if (withChecksum)
                    assets.Add((PackageName + ".sha256", FakeGitHub.AssetUrl("v1.2.0", PackageName + ".sha256"), 90));
                GitHub.Json(Latest, FakeGitHub.ReleaseJson("v1.2.0", body: "## 1.2.0\n- New look", assets: assets.ToArray()));

                GitHub.Redirect(FakeGitHub.AssetUrl("v1.2.0", PackageName), Storage + "pkg");
                GitHub.Bytes(Storage + "pkg", Package, supportRanges);
                string sum = (checksumOverride ?? FakeGitHub.Sha256(Package)) + "  " + PackageName + "\n";
                GitHub.Redirect(FakeGitHub.AssetUrl("v1.2.0", PackageName + ".sha256"), Storage + "sum");
                GitHub.Bytes(Storage + "sum", System.Text.Encoding.UTF8.GetBytes(sum));
            }

            public async Task<StagedUpdate> Prepare(IProgress<DownloadProgress> progress = null)
            {
                var check = await Manager.CheckAsync(CancellationToken.None);
                return await Manager.PrepareAsync(check.Latest, null, progress, CancellationToken.None);
            }

            public void Dispose()
            {
                Client.Dispose();
                Dir.Dispose();
            }
        }

        [Fact]
        public async Task FindsANewerRelease()
        {
            using (var env = new Env())
            {
                env.Publish();
                var check = await env.Manager.CheckAsync(CancellationToken.None);
                Assert.True(check.IsNewer);
                Assert.Equal("1.2.0", check.Latest.Version.ToString());
                Assert.Contains("New look", check.Latest.Notes);
                var request = env.GitHub.Requests.Single();
                Assert.Equal("https", request.RequestUri.Scheme);
                Assert.Null(request.Headers.Authorization); // no token, no credentials
                Assert.Contains("LanShifter", request.Headers.UserAgent.ToString());
            }
        }

        [Theory]
        [InlineData("1.2.0")]
        [InlineData("1.3.0")]
        public async Task NoUpdateWhenAlreadyCurrentOrNewer(string current)
        {
            using (var env = new Env(current))
            {
                env.Publish();
                var check = await env.Manager.CheckAsync(CancellationToken.None);
                Assert.False(check.IsNewer);
                await Assert.ThrowsAsync<UpdateException>(() => env.Manager.PrepareAsync(check.Latest, null, null, CancellationToken.None));
                Assert.Single(env.GitHub.Requests); // nothing was downloaded
            }
        }

        [Fact]
        public async Task NoUpdateWhenTheRepositoryHasNoReleases()
        {
            using (var env = new Env())
            {
                env.GitHub.Routes["https://api.github.com/repos/shahab96capri/LanShifter/releases?per_page=20"] =
                    _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };
                var check = await env.Manager.CheckAsync(CancellationToken.None);
                Assert.Null(check.Latest);
                Assert.False(check.IsNewer);
            }
        }

        [Fact]
        public async Task DownloadsVerifiesAndStages()
        {
            using (var env = new Env())
            {
                env.Publish();
                var reports = new List<DownloadProgress>();
                var staged = await env.Prepare(new SyncProgress<DownloadProgress>(reports.Add));
                Assert.Equal("app v1.2.0", File.ReadAllText(Path.Combine(staged.StagingDir, "LanShifter.exe")));
                Assert.Equal(1.0, reports.Last().Fraction);
                Assert.False(File.Exists(staged.PackagePath + ".part"));
            }
        }

        [Fact]
        public async Task NetworkErrorsAreReportedNotThrownRaw()
        {
            using (var env = new Env())
            {
                env.GitHub.Routes[Latest] = _ => throw new HttpRequestException("No such host is known.");
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Manager.CheckAsync(CancellationToken.None));
                Assert.Equal(UpdateErrorKind.Network, e.Kind);
            }
        }

        [Fact]
        public async Task RateLimitIsExplained()
        {
            using (var env = new Env())
            {
                env.GitHub.Routes[Latest] = _ =>
                {
                    var r = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{\"message\":\"API rate limit exceeded\"}") };
                    r.Headers.Add("X-RateLimit-Remaining", "0");
                    return r;
                };
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Manager.CheckAsync(CancellationToken.None));
                Assert.Equal(UpdateErrorKind.RateLimited, e.Kind);
            }
        }

        [Fact]
        public async Task ServerErrorsAreReported()
        {
            using (var env = new Env())
            {
                env.GitHub.Routes[Latest] = _ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("") };
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Manager.CheckAsync(CancellationToken.None));
                Assert.Equal(UpdateErrorKind.BadResponse, e.Kind);
            }
        }

        [Fact]
        public async Task AnInterruptedDownloadIsNotUsedAndResumesLater()
        {
            using (var env = new Env())
            {
                env.Package = FakeGitHub.Package(new Dictionary<string, string>(AppFiles) { ["big.bin"] = new string('x', 300_000) });
                env.Publish();
                int half = env.Package.Length / 2;
                env.GitHub.Routes[Storage + "pkg"] = _ =>
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BreakingStream(env.Package, half)) };

                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.Interrupted, e.Kind);
                string pkg = Path.Combine(env.Manager.DownloadsDir, env.PackageName);
                Assert.False(File.Exists(pkg));                 // never looks complete
                Assert.False(Directory.Exists(env.Manager.StagingDir));
                Assert.True(new FileInfo(pkg + ".part").Length > 0);

                // The connection is back: the next try asks only for the rest.
                env.GitHub.Bytes(Storage + "pkg", env.Package);
                var staged = await env.Prepare();
                Assert.True(File.Exists(Path.Combine(staged.StagingDir, "big.bin")));
                var resumed = env.GitHub.Requests.Last(r => r.RequestUri.AbsoluteUri == Storage + "pkg");
                Assert.True(resumed.Headers.Range?.Ranges.First().From > 0);
            }
        }

        [Fact]
        public async Task ATruncatedDownloadIsRejected()
        {
            using (var env = new Env())
            {
                env.Publish();
                env.GitHub.Routes[Storage + "pkg"] = _ =>
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(env.Package.Take(100).ToArray()) };
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.Interrupted, e.Kind);
            }
        }

        [Fact]
        public async Task AChecksumMismatchDeletesThePackage()
        {
            using (var env = new Env())
            {
                env.Publish(checksumOverride: new string('a', 64));
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.ChecksumMismatch, e.Kind);
                Assert.Empty(Directory.GetFiles(env.Manager.DownloadsDir));
                Assert.False(Directory.Exists(env.Manager.StagingDir));
            }
        }

        [Fact]
        public async Task AMissingChecksumStopsBeforeDownloading()
        {
            using (var env = new Env())
            {
                env.Publish(withChecksum: false);
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.NoChecksum, e.Kind);
                Assert.DoesNotContain(env.GitHub.Requests, r => r.RequestUri.AbsoluteUri.StartsWith(Storage));
            }
        }

        [Fact]
        public async Task AnInvalidPackageIsRejectedEvenWithAMatchingChecksum()
        {
            using (var env = new Env())
            {
                env.Package = FakeGitHub.RawZip("LanShifter/LanShifter.exe", "LanShifter/LanShifter.Updater.exe", "LanShifter/../../evil.exe");
                env.Publish();
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.InvalidPackage, e.Kind);
                Assert.False(Directory.Exists(env.Manager.StagingDir));
            }
        }

        [Fact]
        public async Task AVersionMismatchInsideThePackageIsRejected()
        {
            using (var env = new Env())
            {
                env.Publish();
                env.Manager.ReadExeVersion = _ => SemVersion.Parse("1.1.0");
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.InvalidPackage, e.Kind);
            }
        }

        [Theory]
        [InlineData("http://release-assets.githubusercontent.com/pkg")]
        [InlineData("https://evil.example.com/pkg")]
        [InlineData("https://release-assets.githubusercontent.com:8080/pkg")]
        public async Task RedirectsAwayFromGitHubAreRefused(string target)
        {
            using (var env = new Env())
            {
                env.Publish();
                env.GitHub.Redirect(FakeGitHub.AssetUrl("v1.2.0", env.PackageName), target);
                var e = await Assert.ThrowsAsync<UpdateException>(() => env.Prepare());
                Assert.Equal(UpdateErrorKind.UntrustedSource, e.Kind);
                Assert.DoesNotContain(env.GitHub.Requests, r => r.RequestUri.AbsoluteUri == target);
            }
        }

        [Fact]
        public async Task ServersWithoutRangeSupportRestartTheDownload()
        {
            using (var env = new Env())
            {
                env.Publish(supportRanges: false);
                Directory.CreateDirectory(env.Manager.DownloadsDir);
                File.WriteAllBytes(Path.Combine(env.Manager.DownloadsDir, env.PackageName + ".part"), new byte[] { 1, 2, 3 });
                var staged = await env.Prepare();
                Assert.Equal(FakeGitHub.Sha256(env.Package), Checksums.Sha256OfFile(staged.PackagePath));
            }
        }

        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> _a;
            public SyncProgress(Action<T> a) => _a = a;
            public void Report(T value) => _a(value);
        }
    }
}
