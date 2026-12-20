# Budget Board logo and icon guide

## Choose an asset

| Need                                                             | Use this master                                                    | Notes                                                                |
| ---------------------------------------------------------------- | ------------------------------------------------------------------ | -------------------------------------------------------------------- |
| Full name in a README or landing page                            | [budget-board-hero.svg](./budget-board-hero.svg)                   | 640 × 260; use at 240 px wide or larger.                             |
| App header at 60 px high                                         | [budget-board-header.svg](./budget-board-header.svg)               | 600 × 140; use at 240 px wide on desktop or 180 px on mobile.        |
| General app tile or square integration icon                      | [budget-board-icon.svg](./budget-board-icon.svg)                   | 512 × 512, with a rounded wood frame and transparent corners.        |
| Apple touch icon or a platform that rounds square corners itself | [budget-board-icon-square.svg](./budget-board-icon-square.svg)     | 512 × 512 with wood filling the square; platform rounds the corners. |
| Android/PWA adaptive icon or a circle-cropped avatar             | [budget-board-icon-maskable.svg](./budget-board-icon-maskable.svg) | Full-bleed slate; keep the artwork inside the central safe area.     |
| Small non-browser placement, displayed at 32 px or larger        | [budget-board-icon-small.svg](./budget-board-icon-small.svg)       | BB monogram; use only when it will render at 32 px or larger.        |
| Browser tab or a placement smaller than 32 px                    | [budget-board-favicon.svg](./budget-board-favicon.svg)             | Arrow-only mark for every browser favicon size.                      |

See the [visual preview](./preview.html) for the marks at common sizes, on light and dark backgrounds, and with platform masks.

## Usage rules

- **Use the arrow for browser favicons.** Use it for `favicon.svg` and every image in `favicon.ico`. A 32 px source works on high-density displays, even in a tab shown at 16 px.
- **The BB monogram needs a 32 px display size.** At 16–24 px, the letters can blur into "88", a hate-symbol code. This limit applies to the rendered size, not the source file. If you don't know the display size, use the arrow.
- **Match the icon to the platform.** Use the square-frame master when the platform rounds the corners. Use the maskable master when the platform may crop to a circle or another shape.
- Preserve the supplied proportions and give the frame at least one visible frame-width of clear space where practical.
- Use an uncluttered background. Don't stretch, crop, recolor, or add shadows, and keep essential artwork inside a maskable icon's safe area.
- Check the export in its destination at its actual display size. Some SVG renderers don't support chalk filters; if yours doesn't, export through a browser or design app that does.

## Design system

The logo pairs a green chalkboard and warm wood frame with chalk lettering, a rising progress line, and a coin.

### Visual rules

- **Use ivory for the name and yellow for progress.** Lettering is ivory `#F4F1E8`. On square marks, the rising line and open arrowhead are yellow `#F2C94C`. The hero is different: its line underlines the name in ivory, and only the coin is yellow.
- Keep the trend line rising, with a dip and an open arrowhead at the upper right. Under lettering, it starts flat like an underline; on its own, it rises from the lower left.
- Use chalk texture on the hero and square-icon masters. The two 32 × 32 marks use flat fills and no filters so they stay clear at small sizes.

### Palette

| Role                | Specification                                                                                                                                         |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| Green slate         | Radial gradient `#2F5D4A` at center to `#1C3B2F` at edge; center 50% across, 45% down; radius 75% of slate bounds. Flat `#24493A` in the small marks. |
| Warm wood frame     | Vertical gradient `#B07A45` at top to `#7A4F28` at bottom. Hero outline `#5C3A1C`; flat `#9A6837` in the small marks.                                 |
| Wooden chalk tray   | Body `#6B4422`; top lip `#8A5A30`.                                                                                                                    |
| Ivory chalk         | `#F4F1E8` for lettering, chalk stick, and hero trend line.                                                                                            |
| Yellow chalk        | `#F2C94C` for the hero coin and trend lines/arrows on square marks.                                                                                   |
| Eraser              | Body `#3B3B3B`; top `#C9A26B`.                                                                                                                        |
| Faint slate smudges | White `#FFFFFF` at 7% opacity with blur; hero only.                                                                                                   |

### Lettering and texture

Use **Shantell Sans** (`700`) for lettering. Set the SVG fallback order to **Patrick Hand**, then the system's generic cursive. The logo embeds a compact Shantell Sans subset, so the wordmark stays consistent without a host font install. The hero wordmark has a 2.5-unit ivory stroke; square-icon `BB` has a 5-unit ivory stroke. The small BB mark uses size 14, a 20-unit width, and a 0.8-unit stroke.

Use a light grain on lettering and a rougher grain on the trend line and coin in the larger marks. Keep the letters mostly opaque; leave the tray, chalk, and eraser smooth. Avoid filters on the 32 × 32 marks.

## Production and export

The SVGs are editable masters with a compact embedded Shantell Sans subset. For release, make a copy and convert its live text to outlines for extra portability. Export PNGs with a renderer that supports the chalk filters.

### Export checklist

1. Choose a master from the table below.
2. Convert the lettering to outlines in a release copy.
3. Export at the required dimensions. Keep every ICO image arrow-only.
4. Check the export at its actual display size and in its target crop.

| Output                                           | Size                     | Source                                                 | Use                                                                                            |
| ------------------------------------------------ | ------------------------ | ------------------------------------------------------ | ---------------------------------------------------------------------------------------------- |
| `favicon.svg`                                    | Vector                   | `budget-board-favicon.svg`                             | Modern browser tabs.                                                                           |
| `favicon.ico`                                    | 16, 24, 32, 48 px        | `budget-board-favicon.svg` at every size               | Legacy browsers, Windows shortcuts, and tools that only read `/favicon.ico`.                   |
| `apple-touch-icon.png`                           | 180 px                   | `budget-board-icon-square.svg`                         | iOS/iPadOS home screen; opaque, with corners rounded by iOS.                                   |
| `icon-192.png`, `icon-512.png`                   | 192, 512 px              | `budget-board-icon.svg`                                | Web app manifest, `purpose: "any"`; 512 px version may also serve integrations that accept it. |
| `icon-maskable-192.png`, `icon-maskable-512.png` | 192, 512 px              | `budget-board-icon-maskable.svg`                       | Web app manifest, `purpose: "maskable"` and adaptive icons.                                    |
| `avatar-512.png`                                 | 512 px                   | `budget-board-icon-maskable.svg`                       | GitHub, Discord, Docker Hub, or social avatar that may be circle-cropped.                      |
| `icon-256.png`                                   | 256 px                   | `budget-board-icon.svg`                                | Integration catalogs or plugin stores that request 256 px.                                     |
| `logo.svg`, `logo-640.png`, `logo-1280.png`      | 640 × 260; 1280 × 520 px | `budget-board-hero.svg`                                | README, documentation site, landing page.                                                      |
| `social-preview.png`                             | 1280 × 640 px            | Hero centered on `#F7F6F2`, with at least 64 px margin | GitHub social preview and Open Graph/link preview cards. Not yet created.                      |

### Web page head

```html
<link rel="icon" href="/favicon.ico" sizes="16x16 24x24 32x32 48x48" />
<link rel="icon" href="/favicon.svg" type="image/svg+xml" />
<link rel="apple-touch-icon" href="/apple-touch-icon.png" />
<link rel="manifest" href="/manifest.webmanifest" />
<meta name="theme-color" content="#1C3B2F" />
```

### Web app manifest icons

```json
"icons": [
  { "src": "/icon-192.png", "sizes": "192x192", "type": "image/png", "purpose": "any" },
  { "src": "/icon-512.png", "sizes": "512x512", "type": "image/png", "purpose": "any" },
  { "src": "/icon-maskable-192.png", "sizes": "192x192", "type": "image/png", "purpose": "maskable" },
  { "src": "/icon-maskable-512.png", "sizes": "512x512", "type": "image/png", "purpose": "maskable" }
]
```

## Construction reference

Use the supplied SVGs as the source of truth. These measurements are for recreating a mark in a vector editor. Coordinates start at the upper left; x increases to the right, and y increases down. Leave the area outside each mark transparent unless the variant is full-bleed.

### Hero: 640 × 260

1. **Board:** Draw a 624 × 226 wood frame at (8, 8), 14-unit corner radii, 2-unit outline. Inset a 588 × 190 slate at (26, 26), 6-unit radii. For faint eraser marks, place white ellipses centered at (170, 90) and (460, 170), radii 110 × 30 and 130 × 25; group at 7% opacity and blur with Gaussian standard deviation 14.
2. **Wordmark and progress line:** Set `Budget Board` at size 88, centered at x=320, baseline y=128, adjusted to a 548-unit width. Use a 2.5-unit ivory stroke. With a 6-unit ivory stroke and round caps/joins, connect (52, 192) → (230, 192) → (275, 180) → (315, 188) → (395, 170) → (435, 177) → (522, 156). Draw the open arrowhead through (498, 152) → (522, 156) → (513, 178). Keep the line clear of the lettering.
3. **Coin:** Center a 22-unit-radius circle at (560, 168), just beyond the arrow tip. Use a 4.5-unit yellow stroke, rounded caps, no fill. Draw an S-shaped stroke crossed by a vertical line for the dollar sign.
4. **Wooden tray:** Place the 640 × 18 tray at (0, 230), 5-unit radii, with a 640 × 5 top lip at the same origin and 2-unit radii. Place the ivory chalk stick (46 × 11, radius 5) at (96, 220). Stack the eraser's 80 × 17 dark body and 80 × 7 tan top at (440, 214), both with 3-unit radii.

### Square icon: 512 × 512

1. **Tile:** Draw the 480 × 480 wood frame at (16, 16), 96-unit radii. Inset a 400 × 400 slate at (56, 56), 60-unit radii. Use the hero gradients; omit frame outline, smudges, coin, and tray.
2. **Monogram and arrow:** Set `BB` at size 200, centered at x=256, baseline y=300, with a 5-unit ivory stroke. With a 16-unit yellow stroke and round caps/joins, connect (110, 380) → (200, 380) → (250, 350) → (300, 366) → (400, 320). Draw the open arrowhead through (366, 312) → (400, 320) → (392, 354).

### Square platform variants: 512 × 512

- **Square-frame:** Same artwork as the square icon, but extend the wood to all canvas edges with square corners. The platform supplies rounding.
- **Maskable:** Fill the canvas with the slate gradient and omit the wood frame. Keep the monogram and arrow within the central safe circle, radius 204.8 centered at (256, 256). Don't put essential artwork outside this circle.

### Small marks: 32 × 32

Both use flat fills: 32 × 32 wood frame at (0, 0), radius 7; 26 × 26 slate at (3, 3), radius 4. Omit gradients and grain.

- **Arrow favicon:** Use 3-unit yellow strokes with round caps/joins. Draw the line through (7, 23) → (13, 17) → (17, 20) → (25, 11), then the open arrowhead through (20, 10.5) → (25.5, 10.5) → (25.5, 16). Omit lettering so it stays clear at 16 px.
- **Small BB icon:** Set `BB` at size 14, centered at x=16, baseline y=18.5, adjusted to 20 units wide, with a 0.8-unit ivory stroke. With 2-unit yellow strokes, draw the underline through (7, 25) → (13, 25) → (16.5, 23) → (19, 24) → (25, 21), then the arrowhead through (22.5, 20.5) → (25, 21) → (24.5, 23.5).
