using System;
using System.Collections.Generic;
using System.Linq;

namespace LanShifter.Core
{
    /// <summary>Modifier state that changes what a physical key types.</summary>
    [Flags]
    public enum Mods
    {
        None = 0,
        Shift = 1,
        AltGr = 2,
    }

    /// <summary>One physical key press: a scan code plus the modifiers held with it.</summary>
    public readonly struct KeyStroke : IEquatable<KeyStroke>
    {
        public KeyStroke(int scanCode, Mods mods)
        {
            ScanCode = scanCode;
            Mods = mods;
        }

        public int ScanCode { get; }
        public Mods Mods { get; }

        public bool Equals(KeyStroke other) => ScanCode == other.ScanCode && Mods == other.Mods;
        public override bool Equals(object obj) => obj is KeyStroke k && Equals(k);
        public override int GetHashCode() => (ScanCode << 3) ^ (int)Mods;
        public override string ToString() => $"sc{ScanCode:X2}{(Mods == Mods.None ? "" : "+" + Mods)}";
    }

    /// <summary>
    /// What every key of one keyboard layout types. Built from Windows at runtime
    /// (see the app's WindowsKeyboardLayouts) or from the built-in tables.
    /// </summary>
    public sealed class KeyboardLayout
    {
        private readonly Dictionary<KeyStroke, string> _typed = new Dictionary<KeyStroke, string>();
        private readonly Dictionary<string, KeyStroke> _strokeFor = new Dictionary<string, KeyStroke>(StringComparer.Ordinal);
        private readonly HashSet<char> _chars = new HashSet<char>();

        public KeyboardLayout(string id, string language, string displayName, long handle = 0)
        {
            Id = id;
            Language = (language ?? "").ToLowerInvariant();
            DisplayName = displayName;
            Handle = handle;
        }

        /// <summary>Stable identifier, e.g. the Windows KLID "00000429" or the HKL in hex.</summary>
        public string Id { get; }

        /// <summary>Two-letter ISO language of the layout, e.g. "fa", "en".</summary>
        public string Language { get; }

        /// <summary>Human name of the language in its own script, e.g. "فارسی".</summary>
        public string DisplayName { get; }

        /// <summary>Windows HKL (0 for built-in tables).</summary>
        public long Handle { get; }

        public int KeyCount => _typed.Count;

        public IEnumerable<KeyValuePair<KeyStroke, string>> Keys => _typed;

        /// <summary>Longest output of any key (Arabic "لا" is two characters).</summary>
        public int MaxOutputLength { get; private set; } = 1;

        public void Add(KeyStroke stroke, string output)
        {
            if (string.IsNullOrEmpty(output) || char.IsControl(output[0]) && output != "\t")
                return;
            _typed[stroke] = output;

            // Prefer the simplest stroke for a character: no modifiers, then Shift, then AltGr.
            // A half-space (ZWNJ) is "Shift+Space" to a person, so that stroke wins for it.
            bool preferred = output == "\u200C" && stroke.ScanCode == ScanCodes.Space;
            if (!_strokeFor.TryGetValue(output, out var existing) || preferred
                || Rank(stroke) < Rank(existing) && !(output == "\u200C" && existing.ScanCode == ScanCodes.Space))
                _strokeFor[output] = stroke;

            foreach (var c in output)
                _chars.Add(c);
            if (output.Length > MaxOutputLength)
                MaxOutputLength = output.Length;
        }

        private static int Rank(KeyStroke s) => ((int)s.Mods * 1000) + s.ScanCode;

        public bool TryType(KeyStroke stroke, out string output) => _typed.TryGetValue(stroke, out output);

        public bool TryGetStroke(string output, out KeyStroke stroke) => _strokeFor.TryGetValue(output, out stroke);

        public bool CanProduce(char c) => _chars.Contains(c);

        /// <summary>The characters on the key at <paramref name="scanCode"/>, used for the widget's legends.</summary>
        public string Legend(int scanCode)
        {
            if (TryType(new KeyStroke(scanCode, Mods.None), out var s))
                return s;
            return "";
        }

        public override string ToString() => $"{DisplayName} ({Language}, {Id})";

        /// <summary>Builds a layout from rows of characters aligned with the US key positions.</summary>
        internal static KeyboardLayout FromRows(string id, string language, string displayName, string normal, string shifted)
        {
            var layout = new KeyboardLayout(id, language, displayName);
            var normalKeys = Split(normal);
            var shiftedKeys = Split(shifted);
            if (normalKeys.Count != ScanCodes.UsPositions.Length || shiftedKeys.Count != ScanCodes.UsPositions.Length)
                throw new ArgumentException($"Layout {id} must define {ScanCodes.UsPositions.Length} keys (got {normalKeys.Count}/{shiftedKeys.Count}).");

            for (int i = 0; i < ScanCodes.UsPositions.Length; i++)
            {
                layout.Add(new KeyStroke(ScanCodes.UsPositions[i], Mods.None), normalKeys[i]);
                layout.Add(new KeyStroke(ScanCodes.UsPositions[i], Mods.Shift), shiftedKeys[i]);
            }
            layout.Add(new KeyStroke(ScanCodes.Space, Mods.None), " ");
            return layout;
        }

        // Rows are written as space-separated keys so multi-character keys and marks stay readable.
        private static List<string> Split(string row) =>
            row.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
               .Select(k => k == "␣" ? " " : k.Replace("◌", ""))
               .Select(k => k == "ZWNJ" ? "\u200C" : k == "ZWJ" ? "\u200D" : k)
               .ToList();
    }

    public static class ScanCodes
    {
        public const int Space = 0x39;

        /// <summary>
        /// Scan codes of the 47 printable keys in US order:
        /// ` 1 2 3 4 5 6 7 8 9 0 - = q w e r t y u i o p [ ] \ a s d f g h j k l ; ' z x c v b n m , . /
        /// </summary>
        public static readonly int[] UsPositions =
        {
            0x29, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D,
            0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x2B,
            0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28,
            0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35,
        };

        /// <summary>All scan codes worth reading from a Windows layout (adds the ISO 102nd key and space).</summary>
        public static readonly int[] Printable = UsPositions.Concat(new[] { 0x56, Space }).ToArray();

        public const int KeyS = 0x1F;
    }
}
