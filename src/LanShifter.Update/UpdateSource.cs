using System;

namespace LanShifter.Update
{
    /// <summary>
    /// Where updates come from: the published releases of the official repository, nothing else.
    /// The asset names here must match what .github/workflows/release.yml uploads.
    /// </summary>
    public static class UpdateSource
    {
        public const string Owner = "shahab96capri";
        public const string Repository = "LanShifter";

        public static readonly Uri LatestReleaseApi = new Uri($"https://api.github.com/repos/{Owner}/{Repository}/releases/latest");
        public static readonly Uri ReleasesApi = new Uri($"https://api.github.com/repos/{Owner}/{Repository}/releases?per_page=20");
        public static readonly Uri RepositoryPage = new Uri($"https://github.com/{Owner}/{Repository}");
        public static readonly Uri ReleasesPage = new Uri($"https://github.com/{Owner}/{Repository}/releases");

        /// <summary>The update package of a version: LanShifter-v1.2.0-win.zip.</summary>
        public static string PackageName(SemVersion version) => $"LanShifter-v{version}-win.zip";

        /// <summary>Its checksum file: LanShifter-v1.2.0-win.zip.sha256 ("&lt;sha256&gt;  &lt;file name&gt;").</summary>
        public static string ChecksumName(SemVersion version) => PackageName(version) + ".sha256";

        /// <summary>The folder at the top of every package, holding the app files.</summary>
        public const string PackageRoot = "LanShifter";

        public const string AppExe = "LanShifter.exe";
        public const string UpdaterExe = "LanShifter.Updater.exe";

        /// <summary>
        /// True for an HTTPS download link of a release asset in the official repository:
        /// https://github.com/shahab96capri/LanShifter/releases/download/&lt;tag&gt;/&lt;file&gt;.
        /// </summary>
        public static bool IsOfficialAssetUrl(Uri url)
        {
            if (url == null || !url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps)
                return false;
            if (!string.Equals(url.Host, "github.com", StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort)
                return false;
            string prefix = $"/{Owner}/{Repository}/releases/download/";
            return url.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && url.UserInfo.Length == 0;
        }

        /// <summary>
        /// GitHub answers an asset link with a redirect to its storage hosts. Only these HTTPS hosts are followed.
        /// </summary>
        public static bool IsAllowedDownloadHost(Uri url)
        {
            if (url == null || !url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length != 0)
                return false;
            string host = url.Host.ToLowerInvariant();
            return host == "github.com"
                || host == "objects.githubusercontent.com"
                || host == "release-assets.githubusercontent.com"
                || host == "github-releases.githubusercontent.com";
        }
    }
}
