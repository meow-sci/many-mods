# Foldpaw

A paired-gate projector for Kitten Space Agency. It fits in an EVA kitten's right paw. The luminous coils show the next shot.

![Foldpaw on Mars](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance's Mods directory so that `foldpaw/mod.toml` is directly inside it. Enable Foldpaw and start with an EVA kitten under your control.

1. Press **P** to equip. Point at terrain or a visible surface, including rocks, vehicle hulls and decks. There is no minimum or maximum shot distance.
2. **Left-click** to fire the indicated color. The gun alternates between the two channel colors. **Right-click** to switch the next shot manually. Right-drag still moves the camera. A gray reticle means the shot is unavailable. Leave at least 1.4 m between gate centres.
3. Walk, run or jump into either doorway from the side facing you when you fired. The view through the opening shows the exit. On the back you see only a moving ring of mist and sparks.
4. Fire again to move the indicated gate. **P** stows the gun. The gates stay open. Press **O** to clear the gates you placed on the selected channel, even with the gun stowed.
5. Use **− / +** on the HUD to resize both gates by ten percentage points per click, from 50% to 400%. Reopening the gun HUD resets the size to 100%.

## Shared channels

Every kitten starts on **Channel 0**. Click the channel number on the HUD to choose another. The two dots show its colors. The text beside them and the gun coils show the next shot.

Guns on the same channel share a pair. One kitten can place the first end and a second kitten can finish the link. Either can move either end. The kitten who fired the latest shot at an end owns that end for clearing. If you clear your half of a shared link, the other gate stays in place and the gun selects the missing color.

| Channel | First | Second |
| --- | --- | --- |
| 0 | Hot pink | Yellow |
| 1 | Cyan | Orange |
| 2 | Violet | Lime |
| 3 | Red | Mint |
| 4 | Blue | Gold |
| 5 | Jade | Magenta |
| 6 | Coral | Ice |
| 7 | Indigo | Peach |
| 8 | Teal | Rose |
| 9 | Amber | Lilac |

## Traversal

Size changes the visible opening, mist and sparks. The physical crossing area stays 1.15 × 1.70 m. Aim the center of a wide rover at the middle of the original opening.

Switching channels, vehicles or kittens leaves every pair working. EVA kittens and vehicles in active physics can travel through either gate. Drive the center of the vehicle through the opening from the front. Even a wide rover transfers as a whole when its center crosses. Leave space on both sides, since solid objects still block vehicles. Saves keep the pairs, channel selections and next colors in `foldpaw.json` beside `universe.xml`.

Mesh shots keep the kitten’s up direction when fired. The oval sits just outside the face. On a wall, aim about a metre above the floor to walk through. On a deck it stands above the point you hit. The opening covers 1.15 × 1.70 m. A vehicle shot follows the hull as it moves and turns, including the rotating Home2 drum. You can place one gate on Earth and the other on Mars. Travel to the second planet with the same kitten, equip again and fire the other color.

Live views share KSA’s spare camera slots. Visible gates get priority. Close extra camera windows to free them. The ring appears on the first shot, even with the HUD hidden. Keep the HUD visible for the reticle and fallback views. Partial crossings use depth occlusion and can show seams at steep angles. See [limitations](docs/known-issues.md).

[Build and design](docs/overview.md) · [In-game checks](docs/game-tests.md)
