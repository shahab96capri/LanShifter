using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace LanShifter
{
    /// <summary>
    /// Moves text between LanShifter and whatever app has focus, through the
    /// clipboard, and puts the person's clipboard back afterwards.
    /// </summary>
    internal sealed class TextBridge
    {
        private Dictionary<string, object> _saved;

        /// <summary>Copies the selection. If nothing is selected, selects the current line first.</summary>
        public async Task<(string Text, bool SelectedLine)> CopyAsync()
        {
            await WaitForModifiersReleasedAsync();
            Save();

            string text = await CopySelectionAsync();
            if (!string.IsNullOrEmpty(text))
                return (text, false);

            // Nothing selected: take the text from the start of the line to the caret.
            Native.Send(
                Native.Key(Native.VK_SHIFT, false),
                Native.Key(Native.VK_HOME, false, extended: true),
                Native.Key(Native.VK_HOME, true, extended: true),
                Native.Key(Native.VK_SHIFT, true));
            await Task.Delay(40);
            text = await CopySelectionAsync();
            return (text, !string.IsNullOrEmpty(text));
        }

        public async Task PasteAsync(string text)
        {
            SetClipboardText(text);
            await Task.Delay(30);
            SendChord('V');
            // Some apps (Electron, browsers) read the clipboard a little later.
            await Task.Delay(350);
            Restore();
        }

        /// <summary>Leaves the text as it was: drops the line selection we made and restores the clipboard.</summary>
        public async Task CancelAsync(bool collapseSelection)
        {
            if (collapseSelection)
                Native.Send(Native.Key(Native.VK_RIGHT, false, true), Native.Key(Native.VK_RIGHT, true, true));
            await Task.Delay(10);
            Restore();
        }

        private async Task<string> CopySelectionAsync()
        {
            uint before = Native.GetClipboardSequenceNumber();
            SendChord('C');
            for (int i = 0; i < 30; i++)
            {
                await Task.Delay(15);
                if (Native.GetClipboardSequenceNumber() != before)
                    break;
            }
            if (Native.GetClipboardSequenceNumber() == before)
                return "";
            await Task.Delay(10);
            return Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : "", "");
        }

        private static void SendChord(char letter)
        {
            ushort vk = letter;
            Native.Send(
                Native.Key(Native.VK_CONTROL, false),
                Native.Key(vk, false),
                Native.Key(vk, true),
                Native.Key(Native.VK_CONTROL, true));
        }

        /// <summary>After the shortcut, wait until the person lets go of Ctrl/Alt/Shift/Win so they don't mix with Ctrl+C.</summary>
        private static async Task WaitForModifiersReleasedAsync()
        {
            int[] mods = { Native.VK_SHIFT, Native.VK_CONTROL, Native.VK_MENU, Native.VK_LWIN, Native.VK_RWIN };
            for (int i = 0; i < 60; i++)
            {
                bool any = false;
                foreach (var m in mods)
                    any |= Native.IsDown(m);
                if (!any)
                    return;
                await Task.Delay(15);
            }
            // Still held: release them on the person's behalf.
            foreach (var m in mods)
                if (Native.IsDown(m))
                    Native.Send(Native.Key((ushort)m, true));
        }

        // ------------------------------------------------------------ clipboard

        private void Save()
        {
            _saved = null;
            try
            {
                var data = Clipboard.GetDataObject();
                if (data == null)
                    return;
                var copy = new Dictionary<string, object>();
                foreach (var format in data.GetFormats(false))
                {
                    try
                    {
                        var value = data.GetData(format, false);
                        if (value != null)
                            copy[format] = value is MemoryStream ms ? new MemoryStream(ms.ToArray()) : value;
                    }
                    catch (Exception)
                    {
                        // Some formats can't be read back (delayed rendering). Skip them.
                    }
                }
                _saved = copy;
            }
            catch (COMException)
            {
            }
        }

        private void Restore()
        {
            var saved = _saved;
            _saved = null;
            Retry(() =>
            {
                if (saved == null || saved.Count == 0)
                {
                    Clipboard.Clear();
                    return true;
                }
                var data = new DataObject();
                foreach (var kv in saved)
                {
                    if (kv.Value is MemoryStream ms)
                        ms.Position = 0;
                    data.SetData(kv.Key, kv.Value);
                }
                Clipboard.SetDataObject(data, true);
                return true;
            }, false);
        }

        private static void SetClipboardText(string text)
        {
            Retry(() =>
            {
                var data = new DataObject();
                data.SetText(text, TextDataFormat.UnicodeText);
                // Keep our temporary copy out of Windows clipboard history (Win+V) and cloud sync.
                data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 0 }));
                data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
                data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
                Clipboard.SetDataObject(data, false);
                return true;
            }, false);
        }

        private static T Retry<T>(Func<T> action, T fallback)
        {
            for (int i = 0; i < 8; i++)
            {
                try
                {
                    return action();
                }
                catch (COMException)
                {
                    System.Threading.Thread.Sleep(20);
                }
                catch (ExternalException)
                {
                    System.Threading.Thread.Sleep(20);
                }
            }
            return fallback;
        }
    }
}
