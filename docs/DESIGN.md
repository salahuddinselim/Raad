# Raad v3.0 (formerly Boost) — DESIGN.md

Source: awesome-design-md `linear.app` (surface ladder, hairlines, single scarce accent, mono for data),
adapted to the approved Raad v2 brief: a quiet Windows 11 utility that follows the system light/dark theme.

## Principles
- Calm, premium through restraint. Hierarchy comes from the surface ladder and hairlines, never shadows.
- One brand colour, Spruce, which runs into lime as the **Spark gradient** (`AccentGradient`): the logo tile, the
  primary button, the health ring, and data bars (drives, top apps, caches). Gold (`Gold`) is only for the logo's
  speed streaks and the "nothing to fix" bolt.

## Logo
- Streak bolt: white forward-leaning bolt + three gold speed streaks on the spruce→lime tile (`Logo.xaml`).
- 16–24 px: tile + one upright bolt, no streaks. One-colour master: `design/logo/raad-bolt-mono.svg`.
- Never: a bare green bolt without the tile and streaks (too close to other brands), two bolts side by side
  (reads as a hate symbol), outlines, drop shadows, or recolouring the streaks.
- Gradients only for the brand: the Spark gradient, the amber `WarnGradient` for low drives and fair health, the
  soft fill under chart lines and the hero panel's wash. No glass, no drop shadows, no cards inside cards, no emoji.
- Glow is reserved for live data: the chart line's soft halo, its pulsing newest point, and the health ring's tip.

## Motion (Motion.cs)
- Everything animates through `Motion`, and nothing moves when Windows' Animation effects is off
  (`SystemParameters.ClientAreaAnimation`).
- Easing: cubic ease-out for movement, a light back-ease (spring) only for things that pop (logo bolt, nav marker,
  button release).
- Page switch: fade + 10–14 px rise, 380/520 ms. Overview staggers its sections 70 ms apart.
- Numbers count to their value (700 ms; health 1200 ms). The health ring sweeps over 1200 ms.
- Bars fill from empty when shown (900 ms, rows rippling 60–120 ms apart), then glide to new values (700 ms).
- Live charts slide one sample per refresh (1.9 s, 30 fps) instead of jumping; the newest point pulses every 1.6 s;
  the 24-hour chart draws in from the left (1.1 s).
- Logo (sidebar): the bolt strikes in (scale 0.4 → 1, spring, 520 ms) and the streaks shoot in from the left
  90 ms apart; then every 7 s the streaks whoosh forward and settle (620 ms).

## Colors
| Token | Dark | Light | Use |
|---|---|---|---|
| canvas | #0F1113 | #EEF0F2 | window and nav rail background, title bar tint |
| content | #15181B | #F8F9FA | page area (rounded top-left, hairline edge) |
| surface-1 | #1A1D20 | #FFFFFF | panels |
| surface-2 | #23272B | #F7F8F8 | raised / hover / selected nav pill |
| hairline | #2C3135 | #E2E5E8 | 1px borders and row dividers |
| hairline-strong | #3A4046 | #CDD2D6 | input borders, bar tracks |
| ink | #E8EAEC | #1B1F23 | primary text |
| ink-muted | #9BA3AB | #5F6872 | secondary text, labels |
| accent (Spruce) | #3FAE8E | #2E8F73 | memory line, start of the Spark gradient |
| spark (lime) | #8EDF86 | #4DBF6A | end of the Spark gradient |
| gold | #FFD75E | #D9A21F | the logo's speed streaks, "all clear" bolt |
| on-accent | #FFFFFF | #FFFFFF | text on primary button |
| cpu | #7A9CC6 | #4F78AD | CPU chart line |
| warn | #D4A13A | #B07F17 | busy band (85–100%), nearly-full drive bars |
| danger | #E06C6C | #C24141 | destructive confirmations only |

## Typography
- UI: Segoe UI Variable (fallback Segoe UI). Display numbers 40 semibold · page headline 28 semibold ·
  section heading 20 semibold · body 14 regular · labels 12 regular muted.
- Data (process names, package names, paths): Cascadia Mono 12 (fallback Consolas).
- Icons: Segoe Fluent Icons (fallback Segoe MDL2 Assets). Overview E9D2, Clean up E74D,
  Startup & background E7E8, Activity E81C, Settings E713.

## Layout
- 8px grid. Nav rail 220px; content column left-aligned, max ~1000px, 40px side padding.
- Radius: 8 panels, 6 buttons/inputs, 4 nav pill, 2 bars.
- Rows 44px with hairline dividers; actions are quiet text buttons right-aligned.

## Components
- **Nav item**: 36px, 4px radius pill; selected = surface-2 fill + 3px Spruce marker on the left.
- **Primary button**: Spark gradient, on-accent text, 6px radius; a white sheen fades in on hover and it dips to 96% when pressed. One per page.
- **Health ring**: 132px, 11px stroke over a surface-2 track, Spark gradient (amber below 75, red below 50), glowing tip.
- **Data bar** (`AnimatedBar`): 4px in lists, 8px for drives, fully rounded, Spark gradient with a faint top sheen.
- **Secondary / text button**: transparent, ink text, surface-2 on hover.
- **Toggle switch**: 40×20 track; off = hairline-strong outline, on = Spruce fill with white knob.
- **Chart**: 2px line fading in from the left over a 7px soft halo, 33% alpha fill fading to 0, no gridlines, warn band 85–100% labelled "busy". Live charts show a dashed guide and "Collecting…" until they fill up.
- **Drive bar**: 8px data bar; amber gradient when free space is under the threshold.

## Agent prompt guide
"Windows 11 utility, Linear-style surface ladder, canvas #111315, panels #1A1D20, hairlines #2C3135,
text #E8EAEC / #9BA3AB, single accent Spruce #3FAE8E used scarcely, Segoe UI Variable, Cascadia Mono for data,
no shadows, no gradients, 8px radius panels."
