using System.Collections.Generic;
using System.IO;
using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class PackageExtractorTests
    {
        private static readonly Dictionary<string, string> Good = new Dictionary<string, string>
        {
            ["LanShifter.exe"] = "app v2",
            ["LanShifter.exe.config"] = "<configuration />",
            ["LanShifter.Updater.exe"] = "updater v2",
            ["README.md"] = "readme",
        };

        private static string Write(TempDir dir, byte[] zip)
        {
            string path = dir.Sub("package.zip");
            File.WriteAllBytes(path, zip);
            return path;
        }

        [Fact]
        public void ExtractsAValidPackage()
        {
            using (var dir = new TempDir())
            {
                var files = PackageExtractor.Extract(Write(dir, FakeGitHub.Package(Good)), dir.Sub("staging"));
                Assert.Equal(4, files.Count);
                Assert.Equal("app v2", File.ReadAllText(Path.Combine(dir.Sub("staging"), "LanShifter.exe")));
            }
        }

        [Theory]
        [InlineData("LanShifter/../evil.exe")]
        [InlineData("LanShifter/../../Windows/evil.exe")]
        [InlineData("/LanShifter/evil.exe")]
        [InlineData("C:/Windows/evil.exe")]
        [InlineData("LanShifter/C:evil.exe")]
        [InlineData("LanShifter/./evil.exe")]
        [InlineData("LanShifter//evil.exe")]
        [InlineData("LanShifter/evil.exe:stream")]
        [InlineData("LanShifter/CON.txt")]
        [InlineData("LanShifter\\..\\evil.exe")]
        public void RejectsPathTraversal(string evil)
        {
            using (var dir = new TempDir())
            {
                var zip = FakeGitHub.RawZip("LanShifter/LanShifter.exe", "LanShifter/LanShifter.Updater.exe", evil);
                var e = Assert.Throws<UpdateException>(() => PackageExtractor.Extract(Write(dir, zip), dir.Sub("staging")));
                Assert.Equal(UpdateErrorKind.InvalidPackage, e.Kind);
                Assert.False(Directory.Exists(dir.Sub("staging")));
                Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(dir.Path), "evil.exe")));
            }
        }

        [Fact]
        public void RejectsFilesOutsideTheAppFolder()
        {
            using (var dir = new TempDir())
            {
                var zip = FakeGitHub.RawZip("LanShifter/LanShifter.exe", "LanShifter/LanShifter.Updater.exe", "autorun.inf");
                Assert.Equal(UpdateErrorKind.InvalidPackage, Assert.Throws<UpdateException>(() => PackageExtractor.Validate(Write(dir, zip))).Kind);
            }
        }

        [Fact]
        public void RejectsAPackageWithoutTheApp()
        {
            using (var dir = new TempDir())
            {
                var zip = FakeGitHub.Package(new Dictionary<string, string> { ["README.md"] = "x", ["LanShifter.Updater.exe"] = "u" });
                var e = Assert.Throws<UpdateException>(() => PackageExtractor.Extract(Write(dir, zip), dir.Sub("staging")));
                Assert.Contains("LanShifter.exe", e.Message);
            }
        }

        [Fact]
        public void RejectsAPackageWithoutTheUpdater()
        {
            using (var dir = new TempDir())
            {
                var zip = FakeGitHub.Package(new Dictionary<string, string> { ["LanShifter.exe"] = "x" });
                Assert.Contains("LanShifter.Updater.exe", Assert.Throws<UpdateException>(() => PackageExtractor.Validate(Write(dir, zip))).Message);
            }
        }

        [Fact]
        public void RejectsTheRepositorySourceArchive()
        {
            using (var dir = new TempDir())
            {
                var zip = FakeGitHub.Package(Good, root: "LanShifter-main");
                Assert.Equal(UpdateErrorKind.InvalidPackage, Assert.Throws<UpdateException>(() => PackageExtractor.Validate(Write(dir, zip))).Kind);
            }
        }

        [Theory]
        [InlineData(new byte[0])]
        [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04, 1, 2, 3 })]
        [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0x00 })]
        public void RejectsFilesThatAreNotZips(byte[] data)
        {
            using (var dir = new TempDir())
                Assert.Equal(UpdateErrorKind.InvalidPackage, Assert.Throws<UpdateException>(() => PackageExtractor.Extract(Write(dir, data), dir.Sub("staging"))).Kind);
        }

        [Fact]
        public void AcceptsBackslashEntriesFromWindowsZipTools()
        {
            using (var dir = new TempDir())
            {
                var zip = FakeGitHub.RawZip("LanShifter\\LanShifter.exe", "LanShifter\\LanShifter.Updater.exe", "LanShifter\\Assets\\x.png");
                var files = PackageExtractor.Extract(Write(dir, zip), dir.Sub("staging"));
                Assert.Contains("Assets/x.png", files);
                Assert.True(File.Exists(Path.Combine(dir.Sub("staging"), "Assets", "x.png")));
            }
        }
    }
}
