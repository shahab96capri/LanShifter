using System;
using System.Windows.Interop;

namespace LanShifter
{
    /// <summary>
    /// Owns the global fix shortcut. Uses its own hidden message window, so the shortcut works even when
    /// the floating key is hidden.
    /// </summary>
    internal sealed class HotkeyService : IDisposable
    {
        private const int HotkeyId = 0x4C53;
        private readonly Settings _settings;
        private readonly HwndSource _source;

        public HotkeyService(Settings settings)
        {
            _settings = settings;
            _source = new HwndSource(new HwndSourceParameters("LanShifter hotkeys")
            {
                ParentWindow = new IntPtr(-3), // HWND_MESSAGE: a message-only window
                WindowStyle = 0,
                Width = 0,
                Height = 0,
            });
            _source.AddHook(WndProc);
        }

        public event Action Pressed;

        /// <summary>True when the shortcut is on and Windows accepted it (no other app owns it).</summary>
        public bool Registered { get; private set; }

        public void Apply()
        {
            Suspend();
            if (!_settings.Shortcut || !_settings.FixHotkey.IsValid)
                return;
            var hk = _settings.FixHotkey;
            Registered = Native.RegisterHotKey(_source.Handle, HotkeyId, hk.NativeModifiers | Native.MOD_NOREPEAT, hk.NativeKey);
            if (!Registered)
                Diagnostics.Log("The shortcut " + hk + " is already used by another app.");
        }

        /// <summary>Releases the shortcut (while recording a new one).</summary>
        public void Suspend()
        {
            if (Registered)
                Native.UnregisterHotKey(_source.Handle, HotkeyId);
            Registered = false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                Pressed?.Invoke();
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Suspend();
            _source.Dispose();
        }
    }
}
