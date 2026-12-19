# Design notes

**Idea.** In Iran, keyboards are sold with both Latin and Persian printed on every key. LanShifter is one of those keys:
`S` on top, `س` below. Pressing it re-types your text on the other legend.

**Palette.** Lapis and gold leaf, the pairing of Persian manuscript illumination.

| Name | Hex | Role |
|---|---|---|
| Lapis | #2A3A9E (face #3546AE to #1E2B7E) | key face |
| Deep lapis | #161E63 | key skirt, slip and panel ground |
| Gold leaf | #D8A84E | Persian legend, results, switches, focus ring |
| Moonstone | #D9DEEA | Latin legend, primary text |
| Mist | #8E97C2 | secondary text |
| Pomegranate | #E8697B | problems |

**Type.** Instrument Sans for Latin, Vazirmatn for Persian and Arabic. Persian is always set one step larger.

**Motion.** One moment, answering the click: the face presses 2.5px, then on success the legend of the language you
meant swells once and the rim glows gold, and a slip slides out showing the result. Nothing changed: a small "no" shake.
Windows' "Show animations" setting off: no shake, no slide, only the glow.
