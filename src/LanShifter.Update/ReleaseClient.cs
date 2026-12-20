using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LanShifter.Update
{
    public struct DownloadProgress
    {
        public DownloadProgress(long received, long total)
        {
            Received = received;
            Total = total;
        }

        public long Received { get; }
        public long Total { get; }
        public double Fraction => Total > 0 ? Math.Min(1.0, (double)Received / Total) : 0;
    }

    /// <summary>
    /// Talks to GitHub over HTTPS without any token: reads the latest release and downloads its assets.
    /// Redirects are followed by hand so every hop can be checked against the allowed hosts.
    /// </summary>
    public sealed class ReleaseClient : IDisposable
    {
        private const int MaxRedirects = 5;
        private const int MaxTextBytes = 256 * 1024;
        private readonly HttpClient _http;

        public ReleaseClient(string appVersion, HttpMessageHandler handler = null)
        {
            handler = handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
            _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LanShifter", string.IsNullOrEmpty(appVersion) ? "0" : appVersion));
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://github.com/shahab96capri/LanShifter)"));
        }

        /// <summary>How long a request may go without receiving data before it counts as interrupted.</summary>
        public TimeSpan StallTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// The newest published stable release (drafts never; pre-releases only when asked for).
        /// Returns null when the repository has no such release yet.
        /// </summary>
        public async Task<GitHubRelease> GetLatestAsync(bool includePreReleases, CancellationToken ct)
        {
            if (!includePreReleases)
            {
                string json = await GetApiAsync(UpdateSource.LatestReleaseApi, ct, allowNotFound: true).ConfigureAwait(false);
                if (json == null)
                    return null;
                var release = GitHubRelease.Parse(json);
                // /releases/latest never returns drafts or pre-releases, but don't rely on it.
                if (!release.Draft && !release.PreRelease && !release.Version.IsPreRelease)
                    return release;
            }
            string list = await GetApiAsync(UpdateSource.ReleasesApi, ct, allowNotFound: true).ConfigureAwait(false);
            return list == null ? null : GitHubRelease.PickLatest(GitHubRelease.ParseList(list), includePreReleases);
        }

        private async Task<string> GetApiAsync(Uri url, CancellationToken ct, bool allowNotFound)
        {
            using (var response = await SendAsync(url, null, "application/vnd.github+json", ct, apiCall: true).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound && allowNotFound)
                    return null;
                if ((int)response.StatusCode == 403 || (int)response.StatusCode == 429)
                {
                    bool limited = response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.FirstOrDefault() == "0"
                                   || (int)response.StatusCode == 429;
                    if (limited)
                        throw new UpdateException(UpdateErrorKind.RateLimited, "GitHub is limiting how often updates can be checked from this network. Try again in an hour.");
                }
                if (!response.IsSuccessStatusCode)
                    throw new UpdateException(UpdateErrorKind.BadResponse, $"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}.");
                return await ReadTextAsync(response, ct).ConfigureAwait(false);
            }
        }

        /// <summary>Downloads a small text asset (the checksum file).</summary>
        public async Task<string> DownloadTextAsync(ReleaseAsset asset, CancellationToken ct)
        {
            RequireOfficial(asset);
            using (var response = await SendAsync(asset.DownloadUrl, null, "application/octet-stream", ct, apiCall: false).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                    throw new UpdateException(UpdateErrorKind.Network, $"{asset.Name} couldn't be downloaded ({(int)response.StatusCode}).");
                return await ReadTextAsync(response, ct).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Downloads an asset to <paramref name="destination"/>. Data goes to "destination.part" first and is
        /// only renamed once complete, so an interrupted download never looks finished. A later call resumes a
        /// partial file when the server supports ranges, and starts over when it doesn't.
        /// </summary>
        public async Task DownloadFileAsync(ReleaseAsset asset, string destination, IProgress<DownloadProgress> progress, CancellationToken ct)
        {
            RequireOfficial(asset);
            string part = destination + ".part";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination)));
            if (File.Exists(destination))
                File.Delete(destination);

            long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (asset.Size > 0 && existing > asset.Size)
            {
                File.Delete(part);
                existing = 0;
            }

            try
            {
                using (var response = await SendAsync(asset.DownloadUrl, existing > 0 ? existing : (long?)null, "application/octet-stream", ct, apiCall: false).ConfigureAwait(false))
                {
                    bool resumed = response.StatusCode == HttpStatusCode.PartialContent;
                    if (!resumed && response.StatusCode != HttpStatusCode.OK)
                        throw new UpdateException(UpdateErrorKind.Network, $"The update package couldn't be downloaded ({(int)response.StatusCode} {response.ReasonPhrase}).");
                    if (resumed && response.Content.Headers.ContentRange?.From != existing)
                    {
                        // The server sent a different part than asked for: drop what we have and let the next try start over.
                        TryDelete(part);
                        throw new UpdateException(UpdateErrorKind.Interrupted, "The download server sent an unexpected part of the file.");
                    }
                    if (!resumed)
                        existing = 0;

                    long total = asset.Size > 0 ? asset.Size : existing + (response.Content.Headers.ContentLength ?? 0);
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
                    {
                        var buffer = new byte[1 << 16];
                        long received = existing;
                        progress?.Report(new DownloadProgress(received, total));
                        while (true)
                        {
                            int n;
                            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(ct))
                            {
                                stall.CancelAfter(StallTimeout);
                                try
                                {
                                    n = await input.ReadAsync(buffer, 0, buffer.Length, stall.Token).ConfigureAwait(false);
                                }
                                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                                {
                                    throw new UpdateException(UpdateErrorKind.Interrupted, "The download stopped receiving data.");
                                }
                            }
                            if (n == 0)
                                break;
                            await output.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
                            received += n;
                            if (asset.Size > 0 && received > asset.Size)
                                throw new UpdateException(UpdateErrorKind.InvalidPackage, "The download is larger than the release says the package is.");
                            progress?.Report(new DownloadProgress(received, total));
                        }
                        if (asset.Size > 0 && received != asset.Size)
                            throw new UpdateException(UpdateErrorKind.Interrupted,
                                $"The download ended early ({received:N0} of {asset.Size:N0} bytes). It will continue from there next time.");
                    }
                }
                File.Move(part, destination);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw new UpdateException(UpdateErrorKind.Cancelled, "The download was cancelled.");
            }
            catch (UpdateException e) when (e.Kind == UpdateErrorKind.InvalidPackage)
            {
                TryDelete(part);
                throw;
            }
            catch (HttpRequestException e)
            {
                throw new UpdateException(UpdateErrorKind.Interrupted, "The connection was lost while downloading the update.", e);
            }
            catch (IOException e) when (!(e is FileNotFoundException))
            {
                throw new UpdateException(UpdateErrorKind.Interrupted, "The download was interrupted: " + e.Message, e);
            }
        }

        private static void RequireOfficial(ReleaseAsset asset)
        {
            if (asset == null || !UpdateSource.IsOfficialAssetUrl(asset.DownloadUrl))
                throw new UpdateException(UpdateErrorKind.UntrustedSource, "Only files published with the official LanShifter releases are downloaded.");
        }

        private async Task<HttpResponseMessage> SendAsync(Uri url, long? rangeFrom, string accept, CancellationToken ct, bool apiCall)
        {
            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                bool allowed = apiCall
                    ? url.Scheme == Uri.UriSchemeHttps && string.Equals(url.Host, "api.github.com", StringComparison.OrdinalIgnoreCase)
                    : UpdateSource.IsAllowedDownloadHost(url);
                if (!allowed)
                    throw new UpdateException(UpdateErrorKind.UntrustedSource, $"The update was redirected to {url.Scheme}://{url.Host}, which isn't a GitHub HTTPS address.");

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
                if (apiCall)
                    request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
                if (rangeFrom.HasValue)
                    request.Headers.Range = new RangeHeaderValue(rangeFrom.Value, null);

                HttpResponseMessage response;
                using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connect.CancelAfter(TimeSpan.FromSeconds(45));
                    try
                    {
                        response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, connect.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new UpdateException(UpdateErrorKind.Network, "GitHub didn't answer in time. Check your internet connection.");
                    }
                    catch (HttpRequestException e)
                    {
                        throw new UpdateException(UpdateErrorKind.Network, "GitHub couldn't be reached. Check your internet connection.", e);
                    }
                }

                int code = (int)response.StatusCode;
                if (code >= 300 && code < 400 && response.Headers.Location != null)
                {
                    var next = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(url, response.Headers.Location);
                    response.Dispose();
                    url = next;
                    continue;
                }
                return response;
            }
            throw new UpdateException(UpdateErrorKind.Network, "GitHub redirected the request too many times.");
        }

        private static async Task<string> ReadTextAsync(HttpResponseMessage response, CancellationToken ct)
        {
            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[16384];
                int n;
                while ((n = await stream.ReadAsync(chunk, 0, chunk.Length, ct).ConfigureAwait(false)) > 0)
                {
                    buffer.Write(chunk, 0, n);
                    if (buffer.Length > MaxTextBytes * 8)
                        throw new UpdateException(UpdateErrorKind.BadResponse, "GitHub's answer was unexpectedly large.");
                }
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose() => _http.Dispose();
    }
}
