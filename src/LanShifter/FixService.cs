using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LanShifter.Core;

namespace LanShifter
{
    internal enum FixOutcome
    {
        Fixed,
        AlreadyRight,
        NothingSelected,
        NeedTwoKeyboards,
        Busy,
    }

    internal sealed class FixResult
    {
        public FixOutcome Outcome;
        public Conversion Conversion;
    }

    /// <summary>One click: read the text, work out the intended language, retype it, put it back.</summary>
    internal sealed class FixService
    {
        private readonly TextBridge _bridge = new TextBridge();
        private readonly Settings _settings;
        private bool _busy;

        public FixService(Settings settings) => _settings = settings;

        public Conversion Last { get; internal set; }

        public IReadOnlyList<KeyboardLayout> Layouts => WindowsKeyboardLayouts.Current();

        public void WarmUp()
        {
            var langs = Layouts.Select(l => l.Language).Distinct().ToList();
            LanguageModels.Bundled.Warm(langs);
        }

        public async Task<FixResult> FixAsync()
        {
            if (_busy)
                return new FixResult { Outcome = FixOutcome.Busy };
            _busy = true;
            try
            {
                var layouts = Layouts;
                if (layouts.Select(l => l.Language).Distinct().Count() < 2)
                    return new FixResult { Outcome = FixOutcome.NeedTwoKeyboards };

                IntPtr target = Native.GetForegroundWindow();
                var active = WindowsKeyboardLayouts.ForWindow(target, layouts);

                var (text, selectedLine) = await _bridge.CopyAsync();
                if (string.IsNullOrEmpty(text))
                {
                    await _bridge.CancelAsync(false);
                    return new FixResult { Outcome = FixOutcome.NothingSelected };
                }

                var converter = new LayoutConverter(layouts);
                var conversion = await Task.Run(() => converter.Convert(text, active));
                if (!conversion.Changed)
                {
                    await _bridge.CancelAsync(selectedLine);
                    return new FixResult { Outcome = FixOutcome.AlreadyRight, Conversion = conversion };
                }

                await _bridge.PasteAsync(conversion.Text);
                Last = conversion;

                if (_settings.SwitchKeyboard && conversion.To != null && conversion.To.Handle != 0)
                    Native.PostMessage(target, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, new IntPtr(conversion.To.Handle));

                return new FixResult { Outcome = FixOutcome.Fixed, Conversion = conversion };
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
