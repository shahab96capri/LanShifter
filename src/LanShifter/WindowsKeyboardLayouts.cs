using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using LanShifter.Core;

namespace LanShifter
{
    /// <summary>Reads the keyboard layouts installed in Windows and what each of their keys types.</summary>
    internal static class WindowsKeyboardLayouts
    {
        private static IntPtr[] _lastList = new IntPtr[0];
        private static IReadOnlyList<KeyboardLayout> _cache = new KeyboardLayout[0];

        public static IntPtr[] InstalledHandles()
        {
            int n = Native.GetKeyboardLayoutList(0, null);
            var list = new IntPtr[Math.Max(n, 0)];
            if (n > 0)
                Native.GetKeyboardLayoutList(n, list);
            return list;
        }

        /// <summary>The installed layouts, re-read only when the list in Windows changes.</summary>
        public static IReadOnlyList<KeyboardLayout> Current()
        {
            var handles = InstalledHandles();
            if (handles.SequenceEqual(_lastList))
                return _cache;

            var layouts = new List<KeyboardLayout>();
            foreach (var hkl in handles)
            {
                var layout = Read(hkl);
                if (layout != null)
                    layouts.Add(layout);
            }
            _lastList = handles;
            _cache = layouts;
            return layouts;
        }

        public static KeyboardLayout ForWindow(IntPtr hwnd, IReadOnlyList<KeyboardLayout> layouts)
        {
            if (hwnd == IntPtr.Zero)
                return null;
            uint thread = Native.GetWindowThreadProcessId(hwnd, out _);
            long hkl = Native.GetKeyboardLayout(thread).ToInt64();
            return layouts.FirstOrDefault(l => l.Handle == hkl);
        }

        private static KeyboardLayout Read(IntPtr hkl)
        {
            int langId = (int)(hkl.ToInt64() & 0xFFFF);
            string lang = "";
            string name = "";
            try
            {
                var culture = new CultureInfo(langId);
                var neutral = culture.IsNeutralCulture ? culture : culture.Parent;
                lang = culture.TwoLetterISOLanguageName;
                name = neutral.NativeName;
                if (name.Length > 0)
                    name = char.ToUpper(name[0], neutral) + name.Substring(1);
            }
            catch (CultureNotFoundException)
            {
                name = $"Keyboard {langId:X4}";
            }

            var layout = new KeyboardLayout(hkl.ToInt64().ToString("X8"), lang, name, hkl.ToInt64());
            var state = new byte[256];
            var buffer = new StringBuilder(8);
            var modsList = new[] { Mods.None, Mods.Shift, Mods.AltGr, Mods.Shift | Mods.AltGr };

            foreach (int sc in ScanCodes.Printable)
            {
                uint vk = Native.MapVirtualKeyEx((uint)sc, Native.MAPVK_VSC_TO_VK_EX, hkl);
                if (vk == 0)
                    continue;

                foreach (var mods in modsList)
                {
                    Array.Clear(state, 0, state.Length);
                    if ((mods & Mods.Shift) != 0)
                        state[Native.VK_SHIFT] = state[Native.VK_LSHIFT] = 0x80;
                    if ((mods & Mods.AltGr) != 0)
                        state[Native.VK_CONTROL] = state[Native.VK_LCONTROL] = state[Native.VK_MENU] = state[Native.VK_RMENU] = 0x80;

                    buffer.Clear();
                    // Flag 4: do not change the keyboard state (Windows 10 1607+), so dead keys don't leak.
                    int r = Native.ToUnicodeEx(vk, (uint)sc, state, buffer, buffer.Capacity, 4, hkl);
                    string output = null;
                    if (r > 0)
                        output = buffer.ToString(0, Math.Min(r, buffer.Length));
                    else if (r < 0 && buffer.Length > 0)
                    {
                        output = buffer.ToString(0, 1); // dead key: record the accent itself
                        FlushDeadKey(hkl, state);
                    }

                    if (!string.IsNullOrEmpty(output) && !output.Any(char.IsControl))
                        layout.Add(new KeyStroke(sc, mods), output);
                }
            }

            // Input methods (Chinese, Japanese…) and broken reads: fall back to a built-in table if we have one.
            if (layout.KeyCount < 30)
            {
                var builtIn = BuiltInLayouts.Find(lang);
                if (builtIn == null)
                    return null;
                var copy = new KeyboardLayout(layout.Id, lang, name, hkl.ToInt64());
                foreach (var kv in builtIn.Keys)
                    copy.Add(kv.Key, kv.Value);
                return copy;
            }
            return layout;
        }

        private static void FlushDeadKey(IntPtr hkl, byte[] state)
        {
            var b = new StringBuilder(8);
            Array.Clear(state, 0, state.Length);
            for (int i = 0; i < 3; i++)
                if (Native.ToUnicodeEx(Native.VK_SPACE, 0x39, state, b, b.Capacity, 4, hkl) >= 0)
                    break;
        }
    }
}
