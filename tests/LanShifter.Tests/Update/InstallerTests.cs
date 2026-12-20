using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class InstallerTests
    {
        private static void Put(string dir, string rel, string text)
        {
            string path = Path.Combine(dir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static string Read(string dir, string rel) => File.ReadAllText(Path.Combine(dir, rel));

        /// <summary>An installed v1 with a user's own files next to it, and a staged v2.</summary>
        private static (string App, string Staging, string Backup) Setup(TempDir t)
        {
            string app = t.Sub("app"), staging = t.Sub("staging");
            Put(app, "LanShifter.exe", "app v1");
            Put(app, "LanShifter.exe.config", "config v1");
            Put(app, "README.md", "readme v1");
            Put(app, "settings.ini", "Left=10");            // portable-style user settings next to the exe
            Put(app, "my notes.txt", "user file");           // anything else the user keeps there

            Put(staging, "LanShifter.exe", "app v2");
            Put(staging, "LanShifter.exe.config", "config v2");
            Put(staging, "LanShifter.Updater.exe", "updater v2");
            Put(staging, "README.md", "readme v2");
            Put(staging, "Docs/CHANGES.md", "new in v2");
            Put(staging, "settings.ini", "Left=999");        // a package must never overwrite user data
            return (app, staging, t.Sub("backup"));
        }

        [Fact]
        public void InstallsTheNewVersionAndKeepsABackup()
        {
            using (var t = new TempDir())
            {
                var (app, staging, backup) = Setup(t);
                var installed = new UpdateInstaller().Install(staging, app, backup, "1.0.0");

                Assert.Equal("app v2", Read(app, "LanShifter.exe"));
                Assert.Equal("updater v2", Read(app, "LanShifter.Updater.exe"));
                Assert.Equal("new in v2", Read(app, "Docs/CHANGES.md"));
                Assert.DoesNotContain("settings.ini", installed);

                Assert.Equal("app v1", Read(backup, "LanShifter.exe"));
                Assert.Equal("config v1", Read(backup, "LanShifter.exe.config"));
                var manifest = File.ReadAllLines(Path.Combine(backup, UpdateInstaller.BackupManifest));
                Assert.Equal("1.0.0", manifest[0]);
                Assert.Contains("LanShifter.exe", manifest);

                Assert.Empty(Directory.GetFiles(app, "*.lsnew", SearchOption.AllDirectories));
                Assert.Empty(Directory.GetFiles(app, "*.lsold", SearchOption.AllDirectories));
            }
        }

        [Fact]
        public void PreservesUserData()
        {
            using (var t = new TempDir())
            {
                var (app, staging, backup) = Setup(t);
                string appData = t.Sub("appdata");
                Put(appData, "settings.ini", "UiLanguage=fa");
                Put(appData, "dictionary.txt", "fa\tسلامت");
                Put(appData, "history.tsv", "2026-12-20\tsghl\tسلام");

                new UpdateInstaller().Install(staging, app, backup, "1.0.0");

                Assert.Equal("Left=10", Read(app, "settings.ini"));
                Assert.Equal("user file", Read(app, "my notes.txt"));
                Assert.Equal("UiLanguage=fa", Read(appData, "settings.ini"));
                Assert.Equal("fa\tسلامت", Read(appData, "dictionary.txt"));
                Assert.Equal("2026-12-20\tsghl\tسلام", Read(appData, "history.tsv"));
            }
        }

        [Fact]
        public void RollsBackEverythingWhenAFileCannotBeReplaced()
        {
            using (var t = new TempDir())
            {
                var (app, staging, backup) = Setup(t);
                var before = Snapshot(app);
                var installer = new UpdateInstaller
                {
                    // Fail half way, after some files have already been swapped.
                    BeforeSwap = rel => { if (rel == "README.md") throw new IOException("disk full"); },
                };

                var e = Assert.Throws<UpdateException>(() => installer.Install(staging, app, backup, "1.0.0"));
                Assert.Equal(UpdateErrorKind.InstallFailed, e.Kind);
                Assert.Equal(before, Snapshot(app));
                Assert.False(Directory.Exists(Path.Combine(app, "Docs")));
            }
        }

        [Fact]
        public void RestoresThePreviousVersionFromTheBackup()
        {
            using (var t = new TempDir())
            {
                var (app, staging, backup) = Setup(t);
                var before = Snapshot(app);
                var installer = new UpdateInstaller();
                var installed = installer.Install(staging, app, backup, "1.0.0");

                // The new version failed to start: put the old one back.
                installer.Restore(backup, app, installed);
                Assert.Equal(before, Snapshot(app));
            }
        }

        [Fact]
        public void RefusesAStagingFolderWithoutTheApp()
        {
            using (var t = new TempDir())
            {
                var (app, staging, backup) = Setup(t);
                File.Delete(Path.Combine(staging, "LanShifter.exe"));
                var before = Snapshot(app);
                Assert.Throws<UpdateException>(() => new UpdateInstaller().Install(staging, app, backup, "1.0.0"));
                Assert.Equal(before, Snapshot(app));
            }
        }

        [Theory]
        [InlineData("settings.ini", true)]
        [InlineData("Data/dictionary.txt", true)]
        [InlineData("history.tsv", true)]
        [InlineData("LanShifter.exe", false)]
        [InlineData("LanShifter.exe.config", false)]
        public void KnowsWhichFilesAreUserData(string rel, bool isData) => Assert.Equal(isData, UpdateInstaller.IsUserData(rel));

        private static string Snapshot(string dir) =>
            string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => f.Substring(dir.Length) + "=" + File.ReadAllText(f)));
    }
}
