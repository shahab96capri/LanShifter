using System.Linq;
using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class ReleaseParsingTests
    {
        private const string Real = @"{
  ""url"": ""https://api.github.com/repos/shahab96capri/LanShifter/releases/1"",
  ""html_url"": ""https://github.com/shahab96capri/LanShifter/releases/tag/v1.2.0"",
  ""id"": 123456, ""author"": { ""login"": ""shahab96capri"", ""id"": 152562418, ""site_admin"": false },
  ""tag_name"": ""v1.2.0"", ""target_commitish"": ""main"", ""name"": ""LanShifter 1.2.0"",
  ""draft"": false, ""prerelease"": false, ""immutable"": false,
  ""created_at"": ""2026-12-20T10:00:00Z"", ""published_at"": ""2026-12-20T10:05:00Z"",
  ""assets"": [
    { ""name"": ""LanShifter-v1.2.0-win.zip"", ""label"": null, ""content_type"": ""application/zip"", ""state"": ""uploaded"",
      ""size"": 2048576, ""digest"": ""sha256:aabbcc"", ""download_count"": 3,
      ""browser_download_url"": ""https://github.com/shahab96capri/LanShifter/releases/download/v1.2.0/LanShifter-v1.2.0-win.zip"" },
    { ""name"": ""LanShifter-v1.2.0-win.zip.sha256"", ""content_type"": ""text/plain"", ""size"": 92,
      ""browser_download_url"": ""https://github.com/shahab96capri/LanShifter/releases/download/v1.2.0/LanShifter-v1.2.0-win.zip.sha256"" }
  ],
  ""tarball_url"": ""https://api.github.com/repos/shahab96capri/LanShifter/tarball/v1.2.0"",
  ""zipball_url"": ""https://api.github.com/repos/shahab96capri/LanShifter/zipball/v1.2.0"",
  ""body"": ""## What's new\r\n- Persian UI \u2014 \u0641\u0627\u0631\u0633\u06cc\n- Updates"",
  ""reactions"": { ""total_count"": 0, ""+1"": 0 }
}";

        [Fact]
        public void ReadsAGitHubReleaseResponse()
        {
            var r = GitHubRelease.Parse(Real);
            Assert.Equal("v1.2.0", r.TagName);
            Assert.Equal(SemVersion.Parse("1.2.0"), r.Version);
            Assert.Equal("LanShifter 1.2.0", r.Name);
            Assert.False(r.Draft);
            Assert.False(r.PreRelease);
            Assert.Contains("فارسی", r.Notes);
            Assert.Contains("\u2014", r.Notes);
            Assert.Equal(2026, r.PublishedAt.Value.Year);
            Assert.Equal(2, r.Assets.Count);
            Assert.Equal(2048576, r.Assets[0].Size);
            Assert.Equal("sha256:aabbcc", r.Assets[0].Digest);
            Assert.Equal("https://github.com/shahab96capri/LanShifter/releases/tag/v1.2.0", r.Page.AbsoluteUri);
        }

        [Fact]
        public void RejectsATagThatIsNotAVersion()
        {
            var e = Assert.Throws<UpdateException>(() => GitHubRelease.Parse(FakeGitHub.ReleaseJson("nightly")));
            Assert.Equal(UpdateErrorKind.BadResponse, e.Kind);
        }

        [Theory]
        [InlineData("")]
        [InlineData("<html>rate limited</html>")]
        [InlineData("{\"tag_name\": \"v1.0.0\"")]
        [InlineData("[1,2,3]")]
        public void RejectsBrokenResponses(string json)
        {
            var e = Assert.Throws<UpdateException>(() => GitHubRelease.Parse(json));
            Assert.Equal(UpdateErrorKind.BadResponse, e.Kind);
        }

        [Fact]
        public void PicksTheNewestStableReleaseIgnoringDraftsAndPreReleases()
        {
            string list = "[" + string.Join(",",
                FakeGitHub.ReleaseJson("v2.0.0", draft: true),
                FakeGitHub.ReleaseJson("v1.9.0-beta.1"),
                FakeGitHub.ReleaseJson("v1.8.0", prerelease: true),
                FakeGitHub.ReleaseJson("v1.10.0"),
                FakeGitHub.ReleaseJson("v1.2.0"),
                FakeGitHub.ReleaseJson("not-a-version")) + "]";
            var all = GitHubRelease.ParseList(list);
            Assert.Equal(5, all.Count); // the unusable tag is skipped
            Assert.Equal("1.10.0", GitHubRelease.PickLatest(all, includePreReleases: false).Version.ToString());
            Assert.Equal("1.10.0", GitHubRelease.PickLatest(all, includePreReleases: true).Version.ToString());
            Assert.Null(GitHubRelease.PickLatest(all.Where(r => r.Draft), false));
        }

        [Fact]
        public void PreReleasesOnlyWhenAskedFor()
        {
            var all = GitHubRelease.ParseList("[" + FakeGitHub.ReleaseJson("v1.3.0-rc.1", prerelease: true) + "," + FakeGitHub.ReleaseJson("v1.2.0") + "]");
            Assert.Equal("1.2.0", GitHubRelease.PickLatest(all, false).Version.ToString());
            Assert.Equal("1.3.0-rc.1", GitHubRelease.PickLatest(all, true).Version.ToString());
        }

        [Fact]
        public void JsonReaderHandlesEscapesAndNesting()
        {
            var o = (System.Collections.Generic.Dictionary<string, object>)Json.Parse("{\"a\":[1,2.5,-3e2,{\"b\":null}],\"s\":\"x\\\"\\\\\\/\\n\\u0633\",\"t\":true}");
            var a = (System.Collections.Generic.List<object>)o["a"];
            Assert.Equal(-300.0, a[2]);
            Assert.Equal("x\"\\/\nس", o["s"]);
            Assert.Equal(true, o["t"]);
            Assert.Throws<System.FormatException>(() => Json.Parse("{\"a\":1,}"));
            Assert.Throws<System.FormatException>(() => Json.Parse(new string('[', 100) + new string(']', 100)));
        }
    }
}
