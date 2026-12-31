using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using LanShifter.Core;

namespace LanShifter
{
    /// <summary>
    /// Watches what is typed and fixes a sentence automatically when it was typed on the
    /// wrong keyboard layout. It keeps the text typed since the last pause or Enter, and
    /// when typing stops it checks the whole stretch, retypes it in the right language
    /// and switches the keyboard to that language.
    /// </summary>
    internal sealed class AutoFixService : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WH_MOUSE_LL = 14;
        private const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
        private const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const int MaxBuffer = 400;

        private readonly Settings _settings;
        private readonly List<char> _buffer = new List<char>();
        private readonly DispatcherTimer _pauseTimer;
        private LowLevelProc _keyProc, _mouseProc;
        private IntPtr _keyHook, _mouseHook;
        private IntPtr _lastForeground;
        private string _lastLang = "";
        private int _lastKeyTick;
        private int _checkedLength = -1;
        private int _safeLength; // prefix already checked and correct
        private bool _busy;
        private bool _enabled;

        public AutoFixService(Settings settings)
        {
            _settings = settings;
            _enabled = settings.AutoFix;
            _pauseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _pauseTimer.Tick += (s, e) => CheckPause();
        }

        public void Start()
        {
            // Load the language models in the background so the first sentence is judged fast.
            LanguageModels.Bundled.Warm(new[] { "en", "fa" });

            _keyProc = KeyboardProc;
            _mouseProc = MouseProc;
            using (var cur = Process.GetCurrentProcess())
            using (var mod = cur.MainModule)
            {
                IntPtr hMod = GetModuleHandle(mod?.ModuleName);
                _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, hMod, 0);
                _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0);
            }
            if (_keyHook == IntPtr.Zero)
                Diagnostics.Log("AutoFix: keyboard hook failed: " + Marshal.GetLastWin32Error());
            _pauseTimer.Start();
        }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                if (!value)
                    ClearBuffer();
            }
        }

        public void Dispose()
        {
            _pauseTimer.Stop();
            if (_keyHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyHook);
                _keyHook = IntPtr.Zero;
            }
            if (_mouseHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
        }

        private void ClearBuffer()
        {
            _buffer.Clear();
            _safeLength = 0;
            _checkedLength = -1;
        }

        // ------------------------------------------------------------ hooks

        private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0 || !_enabled)
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);

            var info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));

            // Our own synthetic keystrokes pass through and are never tracked.
            if (info.dwExtraInfo == Native.InjectedTag)
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            if (msg != WM_KEYDOWN && msg != WM_SYSKEYDOWN)
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);

            // While a fix is being typed, swallow the person's keys so the two don't mix.
            if (_busy)
                return (IntPtr)1;

            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero)
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == (uint)Process.GetCurrentProcess().Id)
            {
                ClearBuffer();
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }

            // Ctrl/Alt: a shortcut, not typing.
            if (Native.IsDown(0x11) || Native.IsDown(0x12))
            {
                ClearBuffer();
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }

            int vk = (int)info.vkCode;

            // Modifier-only keys: leave the text alone.
            if (vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x14
                || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C)
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);

            if (vk == 0x08) // Backspace
            {
                if (_buffer.Count > 0)
                    _buffer.RemoveAt(_buffer.Count - 1);
                if (_safeLength > _buffer.Count)
                    _safeLength = _buffer.Count;
                _lastKeyTick = Environment.TickCount;
                _checkedLength = -1;
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }

            // Arrows, Home/End, Delete, Esc, F-keys: the caret moved or the text is done.
            if (vk == 0x1B || vk == 0x21 || vk == 0x22 || vk == 0x23 || vk == 0x24 || vk == 0x25
                || vk == 0x26 || vk == 0x27 || vk == 0x28 || vk == 0x2D || vk == 0x2E
                || (vk >= 0x70 && vk <= 0x87) || vk == 0x5D)
            {
                ClearBuffer();
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }

            var layouts = WindowsKeyboardLayouts.Current();
            if (layouts.Select(l => l.Language).Distinct().Count() < 2)
            {
                ClearBuffer();
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }
            var active = WindowsKeyboardLayouts.ForWindow(fg, layouts);
            if (active == null)
            {
                ClearBuffer();
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }

            // Focus or language changed: the buffered text belongs somewhere else now.
            if (fg != _lastForeground || active.Language != _lastLang)
            {
                ClearBuffer();
                _lastForeground = fg;
                _lastLang = active.Language;
            }

            // Enter and Tab end the sentence: check it before it lands, so a chat app
            // doesn't send the message before it is fixed.
            if (vk == 0x0D || vk == 0x09)
            {
                if (_buffer.Count > 0 && TryFixSentence(active, layouts, out string fixedText, out int deleteChars, out KeyboardLayout target, out int keepChars))
                {
                    int total = _buffer.Count;
                    _buffer.Clear();
                    StartFix(fixedText, deleteChars, keepChars, total, target, fg, vk, null);
                    return (IntPtr)1; // Enter/Tab is sent again after the fix
                }
                ClearBuffer();
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            }

            // Printable key (letters, digits, punctuation, space): translate it to the
            // character the active layout types and keep it in the sentence buffer.
            bool shift = Native.IsDown(0x10);
            var mods = shift ? Mods.Shift : Mods.None;
            if (!active.TryType(new KeyStroke((int)info.scanCode, mods), out string output) || string.IsNullOrEmpty(output))
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);
            if (output.Length == 1 && char.IsControl(output[0]))
                return CallNextHookEx(_keyHook, nCode, wParam, lParam);

            Add(output);
            return CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }

        private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)
                    ClearBuffer(); // the caret may have moved
            }
            return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private void Add(string text)
        {
            foreach (char c in text)
            {
                if (_buffer.Count >= MaxBuffer)
                {
                    _buffer.RemoveAt(0);
                    if (_safeLength > 0) _safeLength--;
                }
                _buffer.Add(c);
            }
            _lastKeyTick = Environment.TickCount;
            _checkedLength = -1;
        }

        // ------------------------------------------------------------ pause check

        /// <summary>When typing stops, check the whole sentence that was typed.</summary>
        private void CheckPause()
        {
            if (!_enabled || _busy || _buffer.Count == 0 || _buffer.Count == _checkedLength)
                return;
            if (Environment.TickCount - _lastKeyTick < _settings.PauseMs)
                return;

            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg != _lastForeground)
            {
                ClearBuffer();
                return;
            }
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == (uint)Process.GetCurrentProcess().Id)
            {
                ClearBuffer();
                return;
            }

            var layouts = WindowsKeyboardLayouts.Current();
            if (layouts.Select(l => l.Language).Distinct().Count() < 2)
            {
                ClearBuffer();
                return;
            }
            var active = WindowsKeyboardLayouts.ForWindow(fg, layouts);
            if (active == null)
            {
                ClearBuffer();
                return;
            }

            _checkedLength = _buffer.Count;
            if (!TryFixSentence(active, layouts, out string fixedText, out int deleteChars, out KeyboardLayout target, out int keepChars))
            {
                // Correct as it is: remember this prefix so a later fix only replaces what changed.
                _safeLength = _buffer.Count;
                return;
            }

            int total = _buffer.Count;
            _buffer.Clear();
            _checkedLength = -1;
            _safeLength = 0;
            StartFix(fixedText, deleteChars, keepChars, total, target, fg, 0, null);
        }

        // ------------------------------------------------------------ deciding

        private bool TryFixSentence(KeyboardLayout active, IReadOnlyList<KeyboardLayout> layouts,
            out string fixedText, out int deleteChars, out KeyboardLayout target, out int keepChars)
        {
            fixedText = null;
            target = null;
            deleteChars = 0;
            keepChars = 0;
            if (active == null)
                return false;

            string original = new string(_buffer.ToArray());
            if (original.Count(char.IsLetter) < 2)
                return false;

            Conversion conv;
            try
            {
                conv = new LayoutConverter(layouts).Convert(original, active);
            }
            catch
            {
                return false;
            }
            if (!conv.Changed || conv.To == null || conv.From == null || conv.To.Language == active.Language)
                return false;

            // The result must contain at least one real word of the target language.
            // This rejects keyboard mash that merely maps to random letters, like "asdf".
            var targetModel = LanguageModels.Bundled.Get(conv.To.Language);
            if (targetModel == null || !HasKnownWord(conv.Text, targetModel, conv.To.Language))
                return false;

            string result = conv.Text;

            // Keep the already-correct prefix when possible (only retype what follows it).
            int keep = 0;
            if (_safeLength > 0 && _safeLength < original.Length
                && result.StartsWith(original.Substring(0, _safeLength), StringComparison.Ordinal))
                keep = _safeLength;

            // Coming from a caseless script (Persian) to a single English word, the
            // converter adds a capital. Lowercase it unless it is "I" or "I'...".
            if (keep == 0 && conv.To.Language == "en" && IsCaseless(conv.From.Language)
                && result.IndexOf(' ') < 0 && result.Length > 1 && char.IsUpper(result[0])
                && !(result == "I" || result.StartsWith("I'", StringComparison.Ordinal) || result.StartsWith("I’", StringComparison.Ordinal)))
                result = char.ToLowerInvariant(result[0]) + result.Substring(1);

            fixedText = result.Substring(keep);
            deleteChars = original.Length - keep;
            keepChars = keep;
            target = conv.To;
            return true;
        }

        private static bool HasKnownWord(string text, LanguageModel model, string language)
        {
            foreach (var token in text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string core = CoreLetters(token);
                if (core != null && IsKnown(model, core, language))
                    return true;
            }
            return false;
        }

        private static bool IsKnown(LanguageModel model, string word, string language)
        {
            string w = word.ToLowerInvariant().Replace('’', '\'');
            if (language == "fa")
                w = w.Replace('\u064A', '\u06CC').Replace('\u0643', '\u06A9');
            if (model.Frequency(w).HasValue)
                return true;
            if (w.IndexOf('\u200C') >= 0)
                return w.Split('\u200C').Where(p => p.Length > 0).All(p => model.Frequency(p).HasValue);
            return false;
        }

        /// <summary>The letters of a word, without punctuation or digits around it.</summary>
        private static string CoreLetters(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            int a = 0, b = text.Length;
            while (a < b && !char.IsLetter(text[a]))
                a++;
            while (b > a && !(char.IsLetter(text[b - 1]) || text[b - 1] == '\u200C'))
                b--;
            if (b <= a)
                return null;
            return text.Substring(a, b - a);
        }

        private static bool IsCaseless(string lang) =>
            lang == "fa" || lang == "ar" || lang == "he" || lang == "ur";

        // ------------------------------------------------------------ fixing

        private async void StartFix(string fixedText, int deleteChars, int keepChars, int totalChars,
            KeyboardLayout target, IntPtr fg, int delimiterVk, string delimiterText)
        {
            _busy = true;
            try
            {
                // Remove the typed part (one batch of Backspaces).
                if (deleteChars > 0)
                {
                    var backs = new Native.INPUT[deleteChars * 2];
                    for (int i = 0; i < deleteChars; i++)
                    {
                        backs[i * 2] = Native.Key(0x08, false);
                        backs[i * 2 + 1] = Native.Key(0x08, true);
                    }
                    Native.Send(backs);
                    await Task.Delay(Math.Min(250, 40 + deleteChars * 2));
                }

                // Type the converted part as text, independent of the layout (one batch).
                if (!string.IsNullOrEmpty(fixedText))
                {
                    var typed = new Native.INPUT[fixedText.Length * 2];
                    for (int i = 0; i < fixedText.Length; i++)
                    {
                        typed[i * 2] = UnicodeKey(fixedText[i], false);
                        typed[i * 2 + 1] = UnicodeKey(fixedText[i], true);
                    }
                    Native.Send(typed);
                    await Task.Delay(Math.Min(250, 40 + fixedText.Length * 2));
                }

                // Switch the keyboard to the language that was meant.
                if (_settings.SwitchKeyboard && target != null && target.Handle != 0)
                {
                    Native.PostMessage(fg, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, new IntPtr(target.Handle));
                    await Task.Delay(60);
                    _lastLang = target.Language;
                    _lastForeground = fg;
                }

                // Send the Enter/Tab that was held back.
                if (delimiterVk != 0)
                {
                    Native.Send(Native.Key((ushort)delimiterVk, false), Native.Key((ushort)delimiterVk, true));
                }
                else if (!string.IsNullOrEmpty(delimiterText))
                {
                    foreach (char c in delimiterText)
                        Native.Send(UnicodeKey(c, false), UnicodeKey(c, true));
                }

                Diagnostics.Log($"AutoFix: \"{fixedText}\" ({target?.Language}) keep={keepChars} total={totalChars}");
            }
            catch (Exception e)
            {
                Diagnostics.Log("AutoFix failed: " + e.Message);
            }
            finally
            {
                ClearBuffer();
                _busy = false;
            }
        }

        private static Native.INPUT UnicodeKey(char c, bool up) => new Native.INPUT
        {
            type = Native.INPUT_KEYBOARD,
            u = new Native.InputUnion
            {
                ki = new Native.KEYBDINPUT
                {
                    wVk = 0,
                    wScan = c,
                    dwFlags = KEYEVENTF_UNICODE | (up ? Native.KEYEVENTF_KEYUP : 0),
                    dwExtraInfo = Native.InjectedTag,
                },
            },
        };

        // ------------------------------------------------------------ Win32

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode, scanCode, flags, time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
    }
}
