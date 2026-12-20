# Design notes

**Idea.** LanShifter is one key that knows two alphabets. The logo (`assets/brand/LanShifter-logo-original.jpg`) draws
it as an `A` and a `ف` joined by one ribbon with an arrow: the same keystrokes, re-typed in the language you meant.
The interface follows a dark, layered, Windows 11 style built around the logo's electric blue to violet.
Reference mock-up: `docs/design/ui-reference.jpg`.

## Palette

| Token | Hex | Role |
|---|---|---|
| Background | #0B1026 | window ground |
| Surface | #111A33 | cards (at ~72 % opacity, "glass"), widget |
| Secondary surface | #182440 | wells, keycaps, inputs |
| Electric blue | #00A8FF | primary actions, toggles, progress, links |
| Cyan | #22D3EE | the fixed text, focus ring, highlights |
| Purple | #7C3AED | gradient end, ambient light |
| Violet | #A855F7 | gradient end (buttons, progress) |
| Primary text | #F8FAFC | |
| Secondary text | #94A3B8 | captions, secondary labels |
| Success | #22C55E | "fixed", "up to date", "running" |
| Error | #EF4444 | failures; amber #F59E0B for warnings that need an action |

Gradients are limited to the primary button and the progress bar (blue → purple) and the keycap's face. Glow effects are used once:
on the fixed text in the result card.

## Type

Instrument Sans for Latin and Vazirmatn for Persian (both bundled). In the Persian interface Vazirmatn leads, so mixed
lines keep one consistent rhythm; Persian user text is set one point larger. Icons use Segoe Fluent Icons (Windows 11),
falling back to Segoe MDL2 Assets (Windows 10).

## Layout and direction

- LanShifter is a widget only, the same size as 1.0: the 48 px key, the result card (308 px inside) and the settings
  panel (308 px inside), all glass with 18 px corners and a hairline edge.
- Persian flips the card footer and the panel to right-to-left (toggles and buttons on the left, arrows mirrored). The person's own
  text always takes the direction of its first strong character, so `sghl` → `سلام` reads correctly in either interface.
  Versions, shortcuts and sizes are always left-to-right.

## Floating key

A 48 px keycap with the logo mark, as small as LanShifter 1.0's key: click to fix, drag to move, right-click for the
settings panel. After a fix, a card slides out beside it: before → after, the status, "switch keyboard" and the
keyboard-language menu. Neither ever takes focus. Opacity is adjustable (35–100 %) and
returns to 100 % under the mouse.

## Motion

Short and purposeful: the keycap presses 2.5 px; success makes the mark pop once and the rim glow green; nothing to
change gives a small "no" shake and a blue rim; problems glow red. With Windows'
animation effects off, only the colour changes remain.

## Icon

`tools/make_icons.py` cuts the mark out of the original logo's flat background (with edge colours un-mixed so there's
no dark fringe), and writes `src/LanShifter/Assets/LanShifter.ico` with 16, 24, 32, 48, 64, 128 and 256 px frames
(PNG-compressed, transparent, Lanczos-resampled, proportions kept), plus `Mark.png` and `Logo.png` for the app.
