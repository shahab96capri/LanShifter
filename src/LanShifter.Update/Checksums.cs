using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LanShifter.Update
{
    public static class Checksums
    {
        /// <summary>Lower-case hex SHA-256 of a file.</summary>
        public static string Sha256OfFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
                return Hex(sha.ComputeHash(stream));
        }

        public static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>
        /// Reads the expected hash of <paramref name="fileName"/> from a checksum file in the sha256sum format
        /// ("&lt;64 hex&gt;  name" or "&lt;64 hex&gt; *name", one per line). A file holding a single bare hash is
        /// accepted too. Returns null when the file has no usable entry for that name.
        /// </summary>
        public static string ExpectedHash(string checksumText, string fileName)
        {
            if (string.IsNullOrWhiteSpace(checksumText))
                return null;
            var lines = checksumText.Replace("\r", "").Split('\n');
            string single = null;
            int hashLines = 0;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string hash = line.Length >= 64 ? line.Substring(0, 64) : line;
                if (!IsSha256(hash))
                    continue;
                hashLines++;
                string rest = line.Substring(64).Trim();
                if (rest.Length == 0)
                {
                    single = hash;
                    continue;
                }
                if (rest.StartsWith("*", StringComparison.Ordinal))
                    rest = rest.Substring(1);
                if (string.Equals(Path.GetFileName(rest), fileName, StringComparison.OrdinalIgnoreCase))
                    return hash.ToLowerInvariant();
            }
            return hashLines == 1 && single != null ? single.ToLowerInvariant() : null;
        }

        public static bool IsSha256(string s)
        {
            if (s == null || s.Length != 64)
                return false;
            foreach (var c in s)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F'))
                    return false;
            return true;
        }

        /// <summary>Throws unless the file's SHA-256 equals the expected hash (compared in constant time).</summary>
        public static void Verify(string path, string expectedHash)
        {
            if (!IsSha256(expectedHash))
                throw new UpdateException(UpdateErrorKind.NoChecksum, "The release's checksum file doesn't list a valid SHA-256 for the package.");
            string actual = Sha256OfFile(path);
            if (!FixedTimeEquals(actual, expectedHash.ToLowerInvariant()))
                throw new UpdateException(UpdateErrorKind.ChecksumMismatch,
                    "The downloaded package doesn't match the checksum published with the release. It was deleted and nothing was installed.");
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a.Length != b.Length)
                return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
