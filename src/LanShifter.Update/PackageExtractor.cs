using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace LanShifter.Update
{
    /// <summary>
    /// Checks an update package and unpacks it into a staging folder. A package is a zip whose entries all
    /// live under "LanShifter/" and which holds LanShifter.exe and LanShifter.Updater.exe. Anything that
    /// could write outside the staging folder (absolute paths, "..", drive letters, alternate streams) makes
    /// the whole package invalid, so nothing from it is used.
    /// </summary>
    public static class PackageExtractor
    {
        public const int MaxEntries = 2000;
        public const long MaxTotalBytes = 512L * 1024 * 1024;

        private static readonly string[] Required = { UpdateSource.AppExe, UpdateSource.UpdaterExe };

        /// <summary>Validates the archive without extracting. Returns the app-relative paths of its files.</summary>
        public static IReadOnlyList<string> Validate(string zipPath)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                    return Check(zip).Select(e => e.Relative).ToList();
            }
            catch (UpdateException)
            {
                throw;
            }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
            {
                throw new UpdateException(UpdateErrorKind.InvalidPackage, "The update package is not a readable zip file.", e);
            }
        }

        /// <summary>Validates and unpacks into <paramref name="stagingDir"/> (emptied first). Returns the relative file paths.</summary>
        public static IReadOnlyList<string> Extract(string zipPath, string stagingDir)
        {
            string root = Path.GetFullPath(stagingDir);
            if (Directory.Exists(root))
                Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            string rootPrefix = root.EndsWith(Path.DirectorySeparatorChar.ToString()) ? root : root + Path.DirectorySeparatorChar;

            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var files = Check(zip);
                    long written = 0;
                    foreach (var f in files)
                    {
                        string dest = Path.GetFullPath(Path.Combine(root, f.Relative.Replace('/', Path.DirectorySeparatorChar)));
                        if (!dest.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                            throw new UpdateException(UpdateErrorKind.InvalidPackage, $"The package entry \"{f.Entry.FullName}\" points outside the update folder.");
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        using (var input = f.Entry.Open())
                        using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write))
                        {
                            // Count real bytes rather than trusting the sizes the zip declares.
                            var buffer = new byte[81920];
                            int n;
                            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                written += n;
                                if (written > MaxTotalBytes)
                                    throw new UpdateException(UpdateErrorKind.InvalidPackage, "The update package unpacks to more data than an update can hold.");
                                output.Write(buffer, 0, n);
                            }
                        }
                    }
                    return files.Select(f => f.Relative).ToList();
                }
            }
            catch (Exception e)
            {
                TryDelete(root);
                if (e is UpdateException)
                    throw;
                if (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
                    throw new UpdateException(UpdateErrorKind.InvalidPackage, "The update package could not be unpacked: " + e.Message, e);
                throw;
            }
        }

        private sealed class FileEntry
        {
            public ZipArchiveEntry Entry;
            public string Relative;
        }

        private static List<FileEntry> Check(ZipArchive zip)
        {
            if (zip.Entries.Count == 0)
                throw new UpdateException(UpdateErrorKind.InvalidPackage, "The update package is empty.");
            if (zip.Entries.Count > MaxEntries)
                throw new UpdateException(UpdateErrorKind.InvalidPackage, "The update package holds too many files.");

            var files = new List<FileEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long declared = 0;
            foreach (var entry in zip.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (!IsSafeEntryName(name))
                    throw new UpdateException(UpdateErrorKind.InvalidPackage, $"The update package has an unsafe path: \"{entry.FullName}\".");
                bool isDir = name.EndsWith("/", StringComparison.Ordinal);
                string trimmed = name.TrimEnd('/');
                if (!trimmed.Equals(UpdateSource.PackageRoot, StringComparison.OrdinalIgnoreCase)
                    && !trimmed.StartsWith(UpdateSource.PackageRoot + "/", StringComparison.OrdinalIgnoreCase))
                    throw new UpdateException(UpdateErrorKind.InvalidPackage, $"Every file in the package must be inside \"{UpdateSource.PackageRoot}/\"; \"{entry.FullName}\" is not.");
                if (isDir || trimmed.Length == UpdateSource.PackageRoot.Length)
                    continue;

                string relative = trimmed.Substring(UpdateSource.PackageRoot.Length + 1);
                if (!seen.Add(relative))
                    throw new UpdateException(UpdateErrorKind.InvalidPackage, $"The update package lists \"{relative}\" twice.");
                declared += Math.Max(0, entry.Length);
                if (declared > MaxTotalBytes)
                    throw new UpdateException(UpdateErrorKind.InvalidPackage, "The update package unpacks to more data than an update can hold.");
                files.Add(new FileEntry { Entry = entry, Relative = relative });
            }

            foreach (var required in Required)
                if (!seen.Contains(required))
                    throw new UpdateException(UpdateErrorKind.InvalidPackage, $"The update package has no {UpdateSource.PackageRoot}/{required}.");
            return files;
        }

        /// <summary>A relative, forward-slash path with no "..", ".", empty parts, drive letters, streams or odd characters.</summary>
        public static bool IsSafeEntryName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 240)
                return false;
            if (name[0] == '/' || name.IndexOf(':') >= 0 || name.IndexOf('\\') >= 0)
                return false;
            var parts = name.TrimEnd('/').Split('/');
            foreach (var part in parts)
            {
                if (part.Length == 0 || part == "." || part == "..")
                    return false;
                if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal))
                    return false;
                foreach (var c in part)
                    if (c < 0x20 || "<>\"|?*".IndexOf(c) >= 0)
                        return false;
                string stem = part.Split('.')[0].ToUpperInvariant();
                if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]))
                    return false;
            }
            return true;
        }

        private static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
