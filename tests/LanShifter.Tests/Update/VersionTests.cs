using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class VersionTests
    {
        [Theory]
        [InlineData("1.0.0", 1, 0, 0, "")]
        [InlineData("v1.2.3", 1, 2, 3, "")]
        [InlineData("V10.20.30", 10, 20, 30, "")]
        [InlineData("1.2.3-beta.1", 1, 2, 3, "beta.1")]
        [InlineData("1.2.3+build.7", 1, 2, 3, "")]
        [InlineData("1.2.3.0", 1, 2, 3, "")]
        [InlineData("1.2", 1, 2, 0, "")]
        [InlineData(" 2.0.0 \n", 2, 0, 0, "")]
        public void Parses(string text, int major, int minor, int patch, string pre)
        {
            Assert.True(SemVersion.TryParse(text, out var v));
            Assert.Equal(major, v.Major);
            Assert.Equal(minor, v.Minor);
            Assert.Equal(patch, v.Patch);
            Assert.Equal(pre, v.PreRelease);
        }

        [Theory]
        [InlineData("")]
        [InlineData("latest")]
        [InlineData("1")]
        [InlineData("1.2.3.4")]
        [InlineData("1.-2.3")]
        [InlineData("1.2.x")]
        [InlineData("1.2.3-")]
        [InlineData("1.2.3-bad..id")]
        [InlineData("1.2.3-b@d")]
        [InlineData("main")]
        public void RejectsNonVersions(string text) => Assert.False(SemVersion.TryParse(text, out _));

        [Theory]
        [InlineData("1.0.0", "1.0.1")]
        [InlineData("1.0.1", "1.1.0")]
        [InlineData("1.1.0", "2.0.0")]
        [InlineData("1.9.0", "1.10.0")]
        [InlineData("1.0.9", "1.0.10")]
        [InlineData("1.0.0-alpha", "1.0.0")]
        [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
        [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
        [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
        [InlineData("1.0.0-rc.1", "1.0.0")]
        public void OrdersBySemanticVersioning(string lower, string higher)
        {
            var a = SemVersion.Parse(lower);
            var b = SemVersion.Parse(higher);
            Assert.True(a < b);
            Assert.True(b > a);
            Assert.False(a >= b);
            Assert.Equal(-1, a.CompareTo(b));
            Assert.Equal(1, b.CompareTo(a));
        }

        [Fact]
        public void EqualIgnoringPrefixAndBuildMetadata()
        {
            Assert.Equal(SemVersion.Parse("v1.2.3"), SemVersion.Parse("1.2.3+abc"));
            Assert.Equal(SemVersion.Parse("1.2.3.0"), SemVersion.Parse("1.2.3"));
            Assert.Equal("1.2.3-rc.1", SemVersion.Parse("v1.2.3-rc.1").ToString());
        }

        [Fact]
        public void VersionFileIsAValidSemanticVersion()
        {
            string dir = System.AppContext.BaseDirectory;
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "VERSION")))
                dir = System.IO.Path.GetDirectoryName(dir);
            Assert.NotNull(dir);
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "VERSION")).Trim();
            Assert.True(SemVersion.TryParse(text, out var v), $"VERSION holds \"{text}\"");
            Assert.False(v.IsPreRelease);
            Assert.Equal(text, v.ToString());
        }
    }
}
