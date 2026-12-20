using System;
using System.Linq;

namespace LanShifter.Update
{
    /// <summary>The two files of a release an update needs: the package and its published checksum.</summary>
    public sealed class UpdatePlan
    {
        public GitHubRelease Release { get; set; }
        public ReleaseAsset Package { get; set; }
        public ReleaseAsset Checksum { get; set; }
    }

    public static class PackageSelector
    {
        /// <summary>
        /// Finds LanShifter-v&lt;version&gt;-win.zip and its checksum file in a release. Never falls back to the
        /// source code archives GitHub attaches to every release, nor to any asset outside the official repository.
        /// </summary>
        public static UpdatePlan Select(GitHubRelease release)
        {
            if (release == null)
                throw new ArgumentNullException(nameof(release));

            string packageName = UpdateSource.PackageName(release.Version);
            var package = release.Assets.FirstOrDefault(a => string.Equals(a.Name, packageName, StringComparison.OrdinalIgnoreCase));
            if (package == null)
                throw new UpdateException(UpdateErrorKind.NoPackage,
                    $"Release {release.TagName} has no {packageName}, so it can't be installed automatically.");
            if (!UpdateSource.IsOfficialAssetUrl(package.DownloadUrl))
                throw new UpdateException(UpdateErrorKind.UntrustedSource,
                    $"{packageName} doesn't come from the official LanShifter repository over HTTPS.");

            string checksumName = UpdateSource.ChecksumName(release.Version);
            var checksum = release.Assets.FirstOrDefault(a => string.Equals(a.Name, checksumName, StringComparison.OrdinalIgnoreCase))
                        ?? release.Assets.FirstOrDefault(a => string.Equals(a.Name, "SHA256SUMS", StringComparison.OrdinalIgnoreCase)
                                                           || string.Equals(a.Name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));
            if (checksum == null)
                throw new UpdateException(UpdateErrorKind.NoChecksum,
                    $"Release {release.TagName} has no checksum file for {packageName}, so it can't be verified.");
            if (!UpdateSource.IsOfficialAssetUrl(checksum.DownloadUrl))
                throw new UpdateException(UpdateErrorKind.UntrustedSource,
                    $"{checksum.Name} doesn't come from the official LanShifter repository over HTTPS.");

            return new UpdatePlan { Release = release, Package = package, Checksum = checksum };
        }
    }
}
