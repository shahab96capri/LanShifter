# LanShifter

A tiny floating key for Windows that fixes text typed on the wrong keyboard layout.
Typed `sghl o,fd?` with English on when you meant Persian? Select it, press the key, and it becomes `سلام خوبی؟`.

## Use it

1. Run `LanShifter.exe`. A small lapis keycap appears near the bottom-right of the screen.
2. Select mistyped text in any app.
3. Click the key (or press **Ctrl + Alt + Space**). The text is replaced in place, and the keyboard switches to the language you meant.

With nothing selected, it fixes the line you are typing (from the start of the line to the cursor).

- **Drag** the key to move it. It remembers where you leave it.
- **Right-click** the key, or click the tray icon, for settings: switch keyboard after fixing, start with Windows, the shortcut, hide the key, quit.

It needs .NET Framework 4.8, which is already part of Windows 10 (1903+) and Windows 11. Nothing to install.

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

## Build from source

```
dotnet build src/LanShifter -c Release      # LanShifter.exe (net48, WPF), builds on Windows or Linux
dotnet test tests/LanShifter.Tests          # engine tests
python tools/build_models.py src/LanShifter.Core/Models   # regenerate language models (pip install wordfreq)
```

- `src/LanShifter.Core`: layout tables, language models, the converter (platform independent).
- `src/LanShifter`: the WPF widget, Windows layout reading, clipboard and keystroke bridge.

Fonts: Vazirmatn and Instrument Sans (SIL Open Font License). Word frequencies: the `wordfreq` project (CC BY-SA 4.0).
