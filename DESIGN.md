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
| Violet | #A855F7 | dictionary accents |
| Primary text | #F8FAFC | |
| Secondary text | #94A3B8 | captions, inactive navigation |
| Success | #22C55E | "fixed", "up to date", "running" |
| Error | #EF4444 | failures; amber #F59E0B for warnings that need an action |

Gradients are limited to the primary button and icon tiles (blue → purple), the selected navigation item, and two very
soft ambient glows (blue top-right, violet bottom-left) plus the wave under the navigation. Glow effects are used once:
on the fixed text in the result card.

## Type

Instrument Sans for Latin and Vazirmatn for Persian (both bundled). In the Persian interface Vazirmatn leads, so mixed
lines keep one consistent rhythm; Persian user text is set one point larger. Icons use Segoe Fluent Icons (Windows 11),
falling back to Segoe MDL2 Assets (Windows 10).

## Layout and direction

- Main window: custom title bar (always left-to-right, like Windows'), navigation column (250), content panel with
  18 px corners. Cards: 14 px corners, hairline edge lighter at the top, 20 × 16 padding, 14 px gaps.
- Persian flips the whole content area to right-to-left (navigation on the right, arrows mirrored). The person's own
  text always takes the direction of its first strong character, so `sghl` → `سلام` reads correctly in either interface.
  Versions, shortcuts and sizes are always left-to-right.

## Floating key

A glass pill: the keycap with the logo mark (click to fix, drag to move, right-click to open LanShifter) and the current
keyboard language of the app you're typing in. After a fix, a card slides out beside it: before → after, the status,
"switch keyboard" and the keyboard-language menu. Neither ever takes focus. Opacity is adjustable (35–100 %) and
returns to 100 % under the mouse.

## Motion

Short and purposeful: the keycap presses 2.5 px; success makes the mark pop once and the rim glow green; nothing to
change gives a small "no" shake and a blue rim; problems glow red. Pages fade in with an 8 px rise. With Windows'
animation effects off, only the colour changes remain.

## Icon

`tools/make_icons.py` cuts the mark out of the original logo's flat background (with edge colours un-mixed so there's
no dark fringe), and writes `src/LanShifter/Assets/LanShifter.ico` with 16, 24, 32, 48, 64, 128 and 256 px frames
(PNG-compressed, transparent, Lanczos-resampled, proportions kept), plus `Mark.png` and `Logo.png` for the app.
