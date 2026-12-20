using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class PackageSelectionTests
    {
        private static GitHubRelease Release(string tag, params (string, string, long)[] assets) =>
            GitHubRelease.Parse(FakeGitHub.ReleaseJson(tag, assets: assets));

        [Fact]
        public void PicksThePackageAndItsChecksum()
        {
            var plan = PackageSelector.Select(Release("v1.2.0",
                ("LanShifter-v1.1.0-win.zip", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-v1.1.0-win.zip"), 10),
                ("LanShifter-windows.zip", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-windows.zip"), 10),
                ("LanShifter-v1.2.0-win.zip", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-v1.2.0-win.zip"), 10),
                ("LanShifter-v1.2.0-win.zip.sha256", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-v1.2.0-win.zip.sha256"), 1)));
            Assert.Equal("LanShifter-v1.2.0-win.zip", plan.Package.Name);
            Assert.Equal("LanShifter-v1.2.0-win.zip.sha256", plan.Checksum.Name);
        }

        [Fact]
        public void AcceptsASha256SumsFile()
        {
            var plan = PackageSelector.Select(Release("v1.2.0",
                ("LanShifter-v1.2.0-win.zip", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-v1.2.0-win.zip"), 10),
                ("SHA256SUMS.txt", FakeGitHub.AssetUrl("v1.2.0", "SHA256SUMS.txt"), 1)));
            Assert.Equal("SHA256SUMS.txt", plan.Checksum.Name);
        }

        [Fact]
        public void NeverUsesTheSourceCodeArchiveOrTheOldAssetName()
        {
            // v1.0.0 shipped "LanShifter-windows.zip" without a checksum; GitHub's source zip is not an asset at all.
            var e = Assert.Throws<UpdateException>(() => PackageSelector.Select(Release("v1.0.0",
                ("LanShifter-windows.zip", FakeGitHub.AssetUrl("v1.0.0", "LanShifter-windows.zip"), 10))));
            Assert.Equal(UpdateErrorKind.NoPackage, e.Kind);
        }

        [Fact]
        public void RefusesAPackageWithoutChecksum()
        {
            var e = Assert.Throws<UpdateException>(() => PackageSelector.Select(Release("v1.2.0",
                ("LanShifter-v1.2.0-win.zip", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-v1.2.0-win.zip"), 10))));
            Assert.Equal(UpdateErrorKind.NoChecksum, e.Kind);
        }

        [Theory]
        [InlineData("http://github.com/shahab96capri/LanShifter/releases/download/v1.2.0/LanShifter-v1.2.0-win.zip")]
        [InlineData("https://github.com/someone-else/LanShifter/releases/download/v1.2.0/LanShifter-v1.2.0-win.zip")]
        [InlineData("https://example.com/shahab96capri/LanShifter/releases/download/v1.2.0/LanShifter-v1.2.0-win.zip")]
        [InlineData("https://github.com:8443/shahab96capri/LanShifter/releases/download/v1.2.0/LanShifter-v1.2.0-win.zip")]
        [InlineData("https://raw.githubusercontent.com/shahab96capri/LanShifter/main/LanShifter-v1.2.0-win.zip")]
        [InlineData("https://github.com/shahab96capri/LanShifter/archive/refs/heads/main.zip")]
        public void RefusesAssetsOutsideTheOfficialReleases(string url)
        {
            var e = Assert.Throws<UpdateException>(() => PackageSelector.Select(Release("v1.2.0",
                ("LanShifter-v1.2.0-win.zip", url, 10),
                ("LanShifter-v1.2.0-win.zip.sha256", FakeGitHub.AssetUrl("v1.2.0", "LanShifter-v1.2.0-win.zip.sha256"), 1))));
            Assert.Equal(UpdateErrorKind.UntrustedSource, e.Kind);
        }

        [Fact]
        public void AssetNamesFollowTheReleaseConvention()
        {
            var v = SemVersion.Parse("1.2.0");
            Assert.Equal("LanShifter-v1.2.0-win.zip", UpdateSource.PackageName(v));
            Assert.Equal("LanShifter-v1.2.0-win.zip.sha256", UpdateSource.ChecksumName(v));
            Assert.Equal("https://api.github.com/repos/shahab96capri/LanShifter/releases/latest", UpdateSource.LatestReleaseApi.AbsoluteUri);
        }
    }
}
