using System;
using System.Globalization;

namespace LanShifter.Update
{
    /// <summary>
    /// A semantic version, MAJOR.MINOR.PATCH with an optional pre-release label
    /// ("1.2.0-beta.1"). Build metadata after "+" is accepted and ignored, as SemVer 2.0 says.
    /// </summary>
    public sealed class SemVersion : IComparable<SemVersion>, IEquatable<SemVersion>
    {
        public SemVersion(int major, int minor, int patch, string preRelease = "")
        {
            if (major < 0 || minor < 0 || patch < 0)
                throw new ArgumentOutOfRangeException(nameof(major), "Version numbers cannot be negative.");
            Major = major;
            Minor = minor;
            Patch = patch;
            PreRelease = preRelease ?? "";
        }

        public int Major { get; }
        public int Minor { get; }
        public int Patch { get; }
        public string PreRelease { get; }
        public bool IsPreRelease => PreRelease.Length > 0;

        /// <summary>Parses "1.2.3", "v1.2.3", "V1.2.3-rc.1" or "1.2.3+build". Also accepts "1.2" and "1.2.3.0" (assembly versions).</summary>
        public static bool TryParse(string text, out SemVersion version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string s = text.Trim();
            if (s[0] == 'v' || s[0] == 'V')
                s = s.Substring(1);

            int plus = s.IndexOf('+');
            if (plus >= 0)
                s = s.Substring(0, plus);
            string pre = "";
            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                pre = s.Substring(dash + 1);
                s = s.Substring(0, dash);
                if (pre.Length == 0 || !ValidPreRelease(pre))
                    return false;
            }

            var parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4)
                return false;
            var nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || parts[i].Length > 9 || !IsDigits(parts[i]))
                    return false;
                nums[i] = int.Parse(parts[i], CultureInfo.InvariantCulture);
            }
            // A fourth part is only accepted as the ".0" that .NET assembly versions carry.
            if (parts.Length == 4 && nums[3] != 0)
                return false;
            version = new SemVersion(nums[0], nums[1], nums[2], pre);
            return true;
        }

        public static SemVersion Parse(string text) =>
            TryParse(text, out var v) ? v : throw new FormatException($"\"{text}\" is not a version like 1.2.3.");

        private static bool IsDigits(string s)
        {
            foreach (var c in s)
                if (c < '0' || c > '9')
                    return false;
            return true;
        }

        private static bool ValidPreRelease(string pre)
        {
            foreach (var id in pre.Split('.'))
            {
                if (id.Length == 0)
                    return false;
                foreach (var c in id)
                    if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '-'))
                        return false;
            }
            return true;
        }

        public int CompareTo(SemVersion other)
        {
            if (other is null)
                return 1;
            int c = Major.CompareTo(other.Major);
            if (c != 0) return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0) return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0) return c;

            // A release ranks above its own pre-releases: 1.0.0-rc.1 < 1.0.0.
            if (!IsPreRelease || !other.IsPreRelease)
                return IsPreRelease == other.IsPreRelease ? 0 : IsPreRelease ? -1 : 1;

            var a = PreRelease.Split('.');
            var b = other.PreRelease.Split('.');
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                bool an = IsDigits(a[i]), bn = IsDigits(b[i]);
                if (an && bn)
                {
                    c = (a[i].Length == b[i].Length) ? string.CompareOrdinal(a[i], b[i]) : a[i].Length.CompareTo(b[i].Length);
                }
                else if (an != bn)
                {
                    c = an ? -1 : 1; // numeric identifiers rank lower
                }
                else
                {
                    c = string.CompareOrdinal(a[i], b[i]);
                }
                if (c != 0)
                    return Math.Sign(c);
            }
            return a.Length.CompareTo(b.Length);
        }

        public bool Equals(SemVersion other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is SemVersion v && Equals(v);
        public override int GetHashCode() => (Major * 397 ^ Minor) * 397 ^ Patch ^ PreRelease.GetHashCode();
        public static bool operator >(SemVersion a, SemVersion b) => a is object && a.CompareTo(b) > 0;
        public static bool operator <(SemVersion a, SemVersion b) => b is object && b.CompareTo(a) > 0;
        public static bool operator >=(SemVersion a, SemVersion b) => !(a < b);
        public static bool operator <=(SemVersion a, SemVersion b) => !(a > b);

        public override string ToString() =>
            $"{Major}.{Minor}.{Patch}" + (IsPreRelease ? "-" + PreRelease : "");
    }
}
