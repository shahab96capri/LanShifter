using System.IO;
using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class HandoffTests
    {
        [Fact]
        public void ResultSurvivesTheRestart()
        {
            using (var t = new TempDir())
            {
                UpdateHandoff.WriteResult(t.Path, false, "1.1.0", "1.2.0", "Version 1.2.0 didn't start,\nso 1.1.0 was restored.");
                var r = UpdateHandoff.ReadResult(t.Path);
                Assert.Equal("failed", r["status"]);
                Assert.Equal("1.2.0", r["to"]);
                Assert.Equal("Version 1.2.0 didn't start, so 1.1.0 was restored.", r["message"]);
                Assert.Null(UpdateHandoff.ReadResult(t.Sub("nothing")));
            }
        }

        [Fact]
        public void TheNewVersionConfirmsItStartedOnlyWhenExpected()
        {
            using (var t = new TempDir())
            {
                UpdateHandoff.ConfirmStarted(t.Path, "1.2.0");
                Assert.False(File.Exists(Path.Combine(t.Path, UpdateHandoff.StartedFile)));

                File.WriteAllText(Path.Combine(t.Path, UpdateHandoff.ExpectStartFile), "1.2.0");
                UpdateHandoff.ConfirmStarted(t.Path, "1.2.0");
                Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(t.Path, UpdateHandoff.StartedFile)));
                Assert.False(File.Exists(Path.Combine(t.Path, UpdateHandoff.ExpectStartFile)));
            }
        }
    }
}
