# Catman

Catman is the shared manufacturer brand for electrical parts. The lowercase **catman** wordmark,
copper registration stripe and playful **all the W** slogan are intended to read as small, purposeful
industrial printing on a part's housing. Keep the actual electrical ratings in the part definition and
player-facing specifications.

![Catman design contact sheet](contact-sheet.png)

## Originals

Choose the palette to suit the housing colour. Dark variants have pale ink for dark housings and
light variants have graphite ink and a deeper gold bolt for light or white housings. All marks have
transparent surroundings. The service plates include an opaque printed panel with a transparent
margin for the surrounding metal border and hardware.

| Arrangement | For dark housings | For light housings | PNG dimensions |
| --- | --- | --- | ---: |
| Horizontal, with slogan | [SVG](horizontal-dark.svg) · [PNG](horizontal-dark.png) | [SVG](horizontal-light.svg) · [PNG](horizontal-light.png) | 2442 × 630 |
| Stacked, with slogan | [SVG](stacked-dark.svg) · [PNG](stacked-dark.png) | [SVG](stacked-light.svg) · [PNG](stacked-light.png) | 1308 × 672 |
| Wordmark only | [SVG](wordmark-dark.svg) · [PNG](wordmark-dark.png) | [SVG](wordmark-light.svg) · [PNG](wordmark-light.png) | 1308 × 630 |
| Service plate | [SVG](plate-dark.svg) · [PNG](plate-dark.png) | [SVG](plate-light.svg) · [PNG](plate-light.png) | 3000 × 1080 |

The canonical approved original is [plate-dark-original.png](plate-dark-original.png), the 1000 × 360 px
artwork for the 50 × 18 mm dark service plates first used on the five Out of Power Systems housings. This file is
byte-identical to the approved in-game authoring PNG from commit `4aecf0cd`. The outlined plate SVG
and larger PNG reproduce its design at any suitable resolution. Use the [contact sheet](contact-sheet.png)
to compare the variants before applying one to future parts.

## Identity and placement

The W has three normal diagonals and a yellow lightning bolt as the last rising diagonal. The bolt has
the same squared valley baseline and a pointed upper-right end. Its height is 125% of the other W strokes.
Preserve the bolt's aspect ratio and its connection to the W when scaling. The stacked arrangement moves
the original outlines intact, retaining the wordmark, lettering and W proportions.

| Element | Dark housings | Light housings |
| --- | --- | --- |
| Wordmark | `#C9CBCD` | `#253039` |
| Slogan lettering and first three W strokes | `#BBC1C5` | `#394654` |
| Registration stripe | `#BC7B47` | `#A65B2E` |
| Lightning stroke | `#E9BC57` | `#A87413` |
| Optional service plate field | `#253039` | `#EEECE7` |

Use the horizontal mark on a broad unobstructed face, the stacked mark on a narrow face and the
wordmark alone where the slogan would be too small to read. Keep the spacing and silhouette of the chosen
variant and leave its transparent padding clear of screws, seams and optical surfaces. Incorporate the
colour printing into the appropriate diffuse or base-colour texture. Review it at the actual texel density,
after atlas baking and texture encoding, and in a live game closeup before approving a new application.

## Authoring source

The vector originals use explicit outlines and polygons. The PNG originals are rendered from the same
geometry at three times the design coordinate scale. [make.ps1](make.ps1) recreates the eight SVG/PNG pairs,
the exact original-sized plate and the contact sheet on Windows with the system Bahnschrift font.

```powershell
./make.ps1
```

The wordmark is derived from Bahnschrift Bold and the slogan from Bahnschrift Regular. The W and stripe
are custom geometry. The checked-in SVGs contain no live text or external resources, so they can be scaled
or imported by other authoring tools without installing a font. No font files are distributed here. Original
artwork and source are covered by the [repository license](../../LICENSE).

The December 18, 2026 regeneration reproduced all 18 SVG and PNG files byte-for-byte. An independent
vector rendering confirmed the outlines, fill colours and spacing in all eight SVGs. Each production PNG
has an RGBA channel layout and transparent canvas margins.
