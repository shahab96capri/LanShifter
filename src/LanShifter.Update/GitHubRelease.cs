using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LanShifter.Update
{
    public sealed class ReleaseAsset
    {
        public string Name { get; set; }
        public Uri DownloadUrl { get; set; }
        public long Size { get; set; }
        public string ContentType { get; set; }
        /// <summary>GitHub's own "sha256:..." digest of the asset, when the API provides one.</summary>
        public string Digest { get; set; }
    }

    /// <summary>A published GitHub release, read from the Releases API.</summary>
    public sealed class GitHubRelease
    {
        public string TagName { get; set; }
        public SemVersion Version { get; set; }
        public string Name { get; set; }
        public string Notes { get; set; }
        public bool Draft { get; set; }
        public bool PreRelease { get; set; }
        public DateTimeOffset? PublishedAt { get; set; }
        public Uri Page { get; set; }
        public IReadOnlyList<ReleaseAsset> Assets { get; set; } = new ReleaseAsset[0];

        /// <summary>Reads one release object (the answer of /releases/latest).</summary>
        public static GitHubRelease Parse(string json)
        {
            object root;
            try
            {
                root = Json.Parse(json);
            }
            catch (FormatException e)
            {
                throw new UpdateException(UpdateErrorKind.BadResponse, "GitHub sent a release description that could not be read.", e);
            }
            if (!(root is Dictionary<string, object> obj))
                throw new UpdateException(UpdateErrorKind.BadResponse, "GitHub's answer was not a release.");
            return FromObject(obj);
        }

        /// <summary>Reads a list of releases (the answer of /releases).</summary>
        public static IReadOnlyList<GitHubRelease> ParseList(string json)
        {
            object root;
            try
            {
                root = Json.Parse(json);
            }
            catch (FormatException e)
            {
                throw new UpdateException(UpdateErrorKind.BadResponse, "GitHub sent a release list that could not be read.", e);
            }
            if (!(root is List<object> list))
                throw new UpdateException(UpdateErrorKind.BadResponse, "GitHub's answer was not a release list.");
            var result = new List<GitHubRelease>();
            foreach (var item in list.OfType<Dictionary<string, object>>())
            {
                try { result.Add(FromObject(item)); }
                catch (UpdateException) { /* a release with an unusable tag is not a candidate */ }
            }
            return result;
        }

        /// <summary>
        /// The newest release that may be offered: published, not a draft, a pre-release only when asked for,
        /// and tagged with a valid version.
        /// </summary>
        public static GitHubRelease PickLatest(IEnumerable<GitHubRelease> releases, bool includePreReleases) =>
            releases.Where(r => !r.Draft && (includePreReleases || !r.PreRelease && !r.Version.IsPreRelease))
                    .OrderByDescending(r => r.Version)
                    .FirstOrDefault();

        private static GitHubRelease FromObject(Dictionary<string, object> obj)
        {
            string tag = Str(obj, "tag_name");
            if (!SemVersion.TryParse(tag, out var version))
                throw new UpdateException(UpdateErrorKind.BadResponse, $"The release tag \"{tag}\" is not a version like v1.2.3.");

            var assets = new List<ReleaseAsset>();
            if (obj.TryGetValue("assets", out var a) && a is List<object> list)
            {
                foreach (var item in list.OfType<Dictionary<string, object>>())
                {
                    string url = Str(item, "browser_download_url");
                    assets.Add(new ReleaseAsset
                    {
                        Name = Str(item, "name"),
                        DownloadUrl = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u : null,
                        Size = item.TryGetValue("size", out var size) && size is double d ? (long)d : -1,
                        ContentType = Str(item, "content_type"),
                        Digest = Str(item, "digest"),
                    });
                }
            }

            string published = Str(obj, "published_at");
            string page = Str(obj, "html_url");
            return new GitHubRelease
            {
                TagName = tag,
                Version = version,
                Name = Str(obj, "name"),
                Notes = Str(obj, "body") ?? "",
                Draft = obj.TryGetValue("draft", out var dr) && dr is bool db && db,
                PreRelease = obj.TryGetValue("prerelease", out var pr) && pr is bool pb && pb,
                PublishedAt = DateTimeOffset.TryParse(published, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var p) ? p : (DateTimeOffset?)null,
                Page = Uri.TryCreate(page, UriKind.Absolute, out var pg) ? pg : null,
                Assets = assets,
            };
        }

        private static string Str(Dictionary<string, object> obj, string key) =>
            obj.TryGetValue(key, out var v) ? v as string : null;
    }
}
