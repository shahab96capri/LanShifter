# LanShifter

A small floating key for Windows that fixes text typed on the wrong keyboard layout.
Typed `sghl o,fd?` with English on when you meant Persian? Select it, press the key, and it becomes `سلام خوبی؟`.

## Use it

1. Unzip `LanShifter-v<version>-win.zip` and run `LanShifter.exe`. The floating key appears near the bottom-right of the screen.
2. Select mistyped text in any app.
3. Click the key (or press **Ctrl + Alt + Space**). The text is replaced in place and the keyboard switches to the language you meant. The key's ring glows green when it fixed something, blue when there was nothing to change and red when it can't work yet (for example with only one keyboard installed). No card opens.

With nothing selected, it fixes the line you are typing (from the start of the line to the cursor).

- **Drag** the key to move it. It remembers where you leave it, on any monitor.
- **Right-click** the key, or click the tray icon, for the settings panel: your last fix, your keyboards, switch keyboard
  after fixing, start with Windows, the shortcut, the key's opacity, the interface language and updates.
- The interface is available in **English** and **Persian** (right-to-left).

It needs .NET Framework 4.8, which is already part of Windows 10 (1903+) and Windows 11. Nothing to install.

### Your data

Settings are kept in `%APPDATA%\LanShifter\settings.ini`. Updates never touch this folder.

### Updates

Right-click the key and press **Check for updates** / **Update now** in the panel. LanShifter:

1. asks `https://api.github.com/repos/shahab96capri/LanShifter/releases/latest` for the newest published, non-draft, non-prerelease release and compares its tag with the installed version (semantic versioning);
2. downloads `LanShifter-v<version>-win.zip` from that release over HTTPS (only from this repository's release assets) into `%LOCALAPPDATA%\LanShifter\Updates`;
3. checks it against the SHA-256 in `LanShifter-v<version>-win.zip.sha256` from the same release, validates the archive (no paths outside the app folder, required files present, version stamp matches), and unpacks it into a staging folder;
4. starts `LanShifter.Updater.exe` (from a copy outside the app folder) and closes;
5. the updater backs up the current files, swaps in the new ones atomically, restarts LanShifter, and waits for the new version to confirm it started. If anything fails, or the new version doesn't start, it restores the backup and restarts the previous version.

No token or account is needed. LanShifter asks for administrator rights only when its folder isn't writable (for example under Program Files). See [RELEASING.md](RELEASING.md) to publish a version.

### Automatic fixing

LanShifter can also fix text while you type, without selecting it or pressing the shortcut. Type a sentence, then stop typing for a moment (0.9 s by default). LanShifter checks the whole sentence and, if it was typed on the wrong layout, retypes it in the right language and switches the keyboard. Enter and Tab check the text first, then go through, so a message is fixed before it is sent.

- Turn it on or off with **Fix automatically while typing** in the settings panel or the tray menu.
- **Check after typing stops** sets the pause from 0.3 s to 3 s.
- It only changes text when the result reads as real words in the other language. A correct sentence is left alone, and a brand inside a sentence stays (`lk Windows nhvl` becomes `من Windows دارم`).
- Text that was already checked and correct is not typed again; a later fix only replaces what changed.

## How it decides

- **Your keyboards:** it reads every layout installed in Windows (Settings, Time & language) and asks Windows what each key types on each layout, including Shift and AltGr. Any layout works, not only Persian and English.
- **Re-typing:** it replays the same physical key presses on every other installed layout.
- **Recognising the language:** each candidate is scored with word lists and letter-pair statistics for 18 languages (English, Persian, Arabic, Urdu, Russian, Ukrainian, Bulgarian, German, French, Spanish, Italian, Portuguese, Turkish, Hebrew, Polish, Dutch, Greek, Swedish). The version that reads as real language wins.
- **Whole sentences:** the decision is made per stretch of text and then per word, so `lk Windows nhvl` becomes `من Windows دارم` (the brand stays), and text that is already right is left alone.
- **Rebuilding the sentence:** Persian half-spaces come back (`می‌خواهم`, `کتاب‌ها`, `خانه‌ی`), `?` becomes `؟`, Caps Lock mistakes are handled, and English gets its capitals back (`I`, sentence starts). Latin digits stay as you typed them.

Your clipboard is put back after each fix, and LanShifter's temporary copy is kept out of Windows clipboard history.

## Limits

- Apps running as administrator don't accept keystrokes from a normal app. Run LanShifter as administrator too if you need to fix text there.
- A few apps don't support Ctrl+C / Ctrl+V or Shift+Home (some games, remote desktops).
- LanShifter 1.0.0 has no updater: move to 1.1.0 by hand once; updates are automatic from then on.

## Build from source

```
dotnet build src/LanShifter -c Release           # LanShifter.exe (net48, WPF); builds on Windows, or Linux with the WindowsDesktop SDK
dotnet build src/LanShifter.Updater -c Release   # LanShifter.Updater.exe
dotnet test tests/LanShifter.Tests               # engine and update tests
pwsh tools/package.ps1                           # out/LanShifter-v<VERSION>-win.zip and its .sha256
pwsh tools/test-updater.ps1                      # end-to-end updater test on Windows (after packaging)
LanShifter.exe --render-ui <folder>              # renders the key, welcome card and panel states, EN and FA, at 100/150/200 %
python tools/check_resources.py                  # every XAML resource and interface string exists, in both languages
python tools/strings.py                          # regenerates Strings/en.xaml and fa.xaml
python tools/make_icons.py                       # regenerates the icon and logo assets from assets/brand
python tools/build_models.py src/LanShifter.Core/Models   # regenerate language models (pip install wordfreq)
```

- `VERSION`: the one version number. It becomes the assembly version of every project, the version shown in the app, and the release tag.
- `src/LanShifter.Core`: layout tables, language models, the converter (platform independent).
- `src/LanShifter.Update`: release parsing, version comparison, package selection, checksums, safe extraction and the file swap (platform independent, unit tested).
- `src/LanShifter.Updater`: the helper that installs an update after LanShifter closes.
- `src/LanShifter`: the WPF app: floating key, welcome card, settings panel, Windows layout reading, clipboard and keystroke bridge.
- `assets/brand`: the original logo and the cut-outs made from it.

Fonts: Vazirmatn and Instrument Sans (SIL Open Font License). Word frequencies: the `wordfreq` project (CC BY-SA 4.0).
