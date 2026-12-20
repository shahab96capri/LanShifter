using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LanShifter.Update;

namespace LanShifter.Tests.Update
{
    /// <summary>An in-memory stand-in for api.github.com and its release downloads.</summary>
    internal sealed class FakeGitHub : HttpMessageHandler
    {
        public readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> Routes =
            new Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>>(StringComparer.OrdinalIgnoreCase);
        public readonly List<HttpRequestMessage> Requests = new List<HttpRequestMessage>();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Routes.TryGetValue(request.RequestUri.AbsoluteUri, out var route))
                return Task.FromResult(route(request));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"Not Found\"}") });
        }

        public void Json(string url, string json) =>
            Routes[url] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public void Bytes(string url, byte[] data, bool supportRanges = true) =>
            Routes[url] = req =>
            {
                var range = req.Headers.Range?.Ranges.FirstOrDefault();
                if (supportRanges && range?.From is long from && from > 0)
                {
                    var r = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(data.Skip((int)from).ToArray()) };
                    r.Content.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(from, data.Length - 1, data.Length);
                    return r;
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
            };

        /// <summary>GitHub's real behaviour: the asset link redirects to its storage host.</summary>
        public void Redirect(string from, string to) =>
            Routes[from] = _ =>
            {
                var r = new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location = new Uri(to);
                return r;
            };

        public static string AssetUrl(string tag, string name) =>
            $"https://github.com/shahab96capri/LanShifter/releases/download/{tag}/{name}";

        public static string ReleaseJson(string tag, bool draft = false, bool prerelease = false, string body = "Release notes", params (string Name, string Url, long Size)[] assets)
        {
            var a = string.Join(",", assets.Select(x =>
                $"{{\"name\":\"{x.Name}\",\"browser_download_url\":\"{x.Url}\",\"size\":{x.Size},\"content_type\":\"application/zip\",\"state\":\"uploaded\"}}"));
            return "{\"url\":\"https://api.github.com/repos/shahab96capri/LanShifter/releases/1\"," +
                   $"\"html_url\":\"https://github.com/shahab96capri/LanShifter/releases/tag/{tag}\",\"id\":1," +
                   $"\"tag_name\":\"{tag}\",\"name\":\"LanShifter {tag.TrimStart('v')}\",\"draft\":{(draft ? "true" : "false")}," +
                   $"\"prerelease\":{(prerelease ? "true" : "false")},\"created_at\":\"2026-12-20T10:00:00Z\",\"published_at\":\"2026-12-20T10:05:00Z\"," +
                   $"\"assets\":[{a}],\"tarball_url\":\"https://api.github.com/repos/shahab96capri/LanShifter/tarball/{tag}\"," +
                   $"\"zipball_url\":\"https://api.github.com/repos/shahab96capri/LanShifter/zipball/{tag}\",\"body\":{Quote(body)}}}";
        }

        public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";

        /// <summary>A valid package zip for the given files (paths relative to the app folder).</summary>
        public static byte[] Package(IDictionary<string, string> files, string root = "LanShifter")
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    foreach (var f in files)
                    {
                        var e = zip.CreateEntry(root.Length > 0 ? root + "/" + f.Key : f.Key);
                        using (var w = new StreamWriter(e.Open()))
                            w.Write(f.Value);
                    }
                }
                return ms.ToArray();
            }
        }

        public static byte[] RawZip(params string[] entryNames)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var n in entryNames)
                        using (var w = new StreamWriter(zip.CreateEntry(n).Open()))
                            w.Write("x");
                return ms.ToArray();
            }
        }

        public static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
                return Checksums.Hex(sha.ComputeHash(data));
        }
    }

    /// <summary>A stream that delivers some bytes and then fails, like a dropped connection.</summary>
    internal sealed class BreakingStream : Stream
    {
        private readonly byte[] _data;
        private readonly int _breakAt;
        private int _pos;

        public BreakingStream(byte[] data, int breakAt)
        {
            _data = data;
            _breakAt = breakAt;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= _breakAt)
                throw new IOException("The connection was reset.");
            int n = Math.Min(count, _breakAt - _pos);
            Array.Copy(_data, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    internal sealed class TempDir : IDisposable
    {
        public TempDir() => Directory.CreateDirectory(Path);
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lanshifter-tests-" + Guid.NewGuid().ToString("N"));
        public string Sub(string name) => System.IO.Path.Combine(Path, name);
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (Exception) { }
        }
    }
}
