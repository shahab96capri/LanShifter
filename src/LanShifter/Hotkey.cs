using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace LanShifter
{
    /// <summary>A global shortcut: modifier keys plus one key, stored as "Ctrl+Alt+Space".</summary>
    internal readonly struct Hotkey : IEquatable<Hotkey>
    {
        public static readonly Hotkey Default = new Hotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.Space);

        public Hotkey(ModifierKeys modifiers, Key key)
        {
            Modifiers = modifiers;
            Key = key;
        }

        public ModifierKeys Modifiers { get; }
        public Key Key { get; }

        /// <summary>At least one of Ctrl, Alt or Win, and a key that isn't itself a modifier.</summary>
        public bool IsValid =>
            (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0 && !IsModifier(Key) && Key != Key.None;

        public uint NativeModifiers =>
            ((Modifiers & ModifierKeys.Alt) != 0 ? Native.MOD_ALT : 0) |
            ((Modifiers & ModifierKeys.Control) != 0 ? Native.MOD_CONTROL : 0) |
            ((Modifiers & ModifierKeys.Shift) != 0 ? Native.MOD_SHIFT : 0) |
            ((Modifiers & ModifierKeys.Windows) != 0 ? Native.MOD_WIN : 0);

        public uint NativeKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

        /// <summary>The keys in order, for showing as keycaps: Ctrl, Alt, Shift, Win, key.</summary>
        public IEnumerable<string> Parts
        {
            get
            {
                if ((Modifiers & ModifierKeys.Control) != 0) yield return "Ctrl";
                if ((Modifiers & ModifierKeys.Alt) != 0) yield return "Alt";
                if ((Modifiers & ModifierKeys.Shift) != 0) yield return "Shift";
                if ((Modifiers & ModifierKeys.Windows) != 0) yield return "Win";
                yield return KeyName(Key);
            }
        }

        public override string ToString() => string.Join("+", Parts);

        public static bool TryParse(string text, out Hotkey hotkey)
        {
            hotkey = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            var mods = ModifierKeys.None;
            Key key = Key.None;
            foreach (var raw in text.Split('+').Select(p => p.Trim()).Where(p => p.Length > 0))
            {
                switch (raw.ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= ModifierKeys.Control; break;
                    case "alt": mods |= ModifierKeys.Alt; break;
                    case "shift": mods |= ModifierKeys.Shift; break;
                    case "win": case "windows": mods |= ModifierKeys.Windows; break;
                    default:
                        if (key != Key.None || !TryKey(raw, out key))
                            return false;
                        break;
                }
            }
            hotkey = new Hotkey(mods, key);
            return hotkey.IsValid;
        }

        private static bool TryKey(string name, out Key key)
        {
            if (name.Length == 1 && char.IsDigit(name[0]))
                return Enum.TryParse("D" + name, out key);
            return Enum.TryParse(name, true, out key) && Enum.IsDefined(typeof(Key), key);
        }

        public static string KeyName(Key key)
        {
            if (key >= Key.D0 && key <= Key.D9)
                return ((int)(key - Key.D0)).ToString();
            switch (key)
            {
                case Key.Space: return "Space";
                case Key.OemQuestion: return "/";
                case Key.OemPeriod: return ".";
                case Key.OemComma: return ",";
                case Key.OemMinus: return "-";
                case Key.OemPlus: return "=";
                case Key.OemSemicolon: return ";";
                case Key.OemQuotes: return "'";
                case Key.OemOpenBrackets: return "[";
                case Key.OemCloseBrackets: return "]";
                case Key.OemPipe: return "\\";
                case Key.OemTilde: return "`";
                default: return key.ToString();
            }
        }

        public static bool IsModifier(Key k) =>
            k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt ||
            k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin || k == Key.System;

        public bool Equals(Hotkey other) => Modifiers == other.Modifiers && Key == other.Key;
        public override bool Equals(object obj) => obj is Hotkey h && Equals(h);
        public override int GetHashCode() => ((int)Modifiers << 16) ^ (int)Key;
    }
}
