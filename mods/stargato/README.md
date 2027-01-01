# Stargato

A paired-gate projector for Kitten Space Agency. It fits in an EVA kitten's right paw. The weathered steel and green enamel raygun carries a pair of trapezoids on its sides. Its glowing tip shows the channel color and the rings show the next shot.

The projector powers up and down with **P**. Each successful shot makes a zap, with a lower pitch for the dashed end. The faster a kitten or vehicle crosses a gate, the shorter and higher the whoosh. The game’s SFX slider controls all four effects.

![An EVA kitten seen through both pink gates on Mars](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance's Mods directory so that `stargato/mod.toml` is directly inside it. Enable Stargato and start with an EVA kitten under your control.

1. Press **P** to equip. Point at terrain or a visible surface, including rocks, vehicle hulls and decks. There is no minimum or maximum shot distance.
2. Press **V** or click **Surface** to choose **Parallel** (flat against the surface) or **Perpendicular** (bottom edge on the point you click, rising away from the surface). Left-click to place the selected end. Hold and drag vertically to pivot from either starting angle. A quarter turn snaps at **90°**. Right-click swaps between solid and dashed rims and right-drag moves the camera.
3. Press **G** to edit a live gate on the selected channel. Point at a specific gate on that channel to pick it. Away from both gates, **G** returns to the last one you edited or fired. Click **Switch** to edit the other end without changing your next shot. The white outline marks the selected rim. With just one gate the button reads **Single**.
   - Bring the selected gate’s center into view. Click **Translate**, **Rotate** or **Scale**. The ring hides and the vehicle editor’s handles appear on the gate. Red points right across the gate, green points up and blue points out of the front.
   - Drag an arrow to move along that axis, a ring to rotate around the center with **90°** snaps, or any square handle to resize uniformly from **50% to 500%**. Orbit the camera if a ring is edge-on.
   - The second line shows live X, Y and Z values to one decimal place. Translate shows offsets from the placed center in metres along the current arrows. Rotate shows angles from the placed orientation in degrees. Scale shows the same percentage for each axis because the gate scales uniformly.
   - Release to keep the change and return to the ring. **Escape** returns without changing the gate. **G** closes the editor.
4. Place the other end at least 1.69 m from the first at default size. Walk, jump, fall or drive through either gate from the glowing front. The back shows only mist and sparks. A gray reticle means the shot is unavailable.
5. Fire again to replace the indicated gate. **P** stows the gun and leaves the gates active. **O** clears your gates on the selected channel, even while stowed.

## Projector HUD

- Drag the six dots to the left of channel 0 to move the panel. Drag the lower-right corner to resize it from **60% to 180%**. Right-click the corner to restore 100%. The panel remembers its position and scale, and the projector remembers the placement mode.
- Select a channel in the left column. Its solid and dashed icons light up as each gate goes live. Click **Solid** or **Dashed** to select the next shot.
- Set **Size** for new gates on this channel with **− / +** in ten percentage point steps, or drag the percentage up or down from **50% to 500%**. Right-click the percentage to reset it to 100%. The setting survives stowing and saving. **Apply** resizes live gates on the channel. Use the **Scale** gizmo to change just one.

In **Mods > Stargato**, **Enabled [P]** equips or stows the projector and shows or hides the HUD. It follows the same state as **P**. Stowing leaves existing gates active. The switch is available when controlling an EVA kitten in flight view.

**Alternate views at rest** is off by default. Turn it on to save GPU time while the camera is steady. Each live view refreshes every other frame, so motion inside a portal can appear one frame late. Moving the camera restores full-rate updates. The rims and controls always update at full speed.

Use the sliders to set the opening and closing time (100–1,000 ms, default 250 ms) and ring transparency (0–100%, default 50%). Both settings persist in the game instance. While equipped, G takes the place of EVA supplies.

## Shared channels

Every kitten starts on **Channel 0**. Click the channel number on the HUD to choose another. Each channel has one color. Its tab lights up a solid or dashed trapezoid for each live gate. The HUD label, reticle and gun coils show the next shot. Press **G** after switching channels to adjust the new selection. If the channel is empty, a hint appears and the other channels stay untouched.

Guns on the same channel share a pair. One kitten can place the first end and a second kitten can finish the link. Either can move either end. The kitten who fired the latest shot at an end owns that end for clearing. If you clear your half of a shared link, the other gate stays in place and the gun selects the missing end.

| Channel | Color |
| --- | --- |
| 0 | Hot pink |
| 1 | Cyan |
| 2 | Yellow |
| 3 | Bright red |

## Traversal

At 100%, a gate is 2.125 m tall, 1.4375 m across the top and 1.725 m across the bottom. The crossing area scales with the opening. Aim the center of a wide rover through it.

Switching channels, vehicles or kittens leaves every pair working. EVA kittens and vehicles in active physics can travel through either gate. Drive the center of the vehicle through the opening from the front. Even a wide rover transfers as a whole when its center crosses. Leave space on both sides, since solid objects still block vehicles. Saves keep the pairs, channel selections and next shots in `stargato.json` beside `universe.xml`.

The gate sits just outside the surface. On a wall, aim about a metre above the floor to walk through. On a deck, choose Parallel and click below you to fall through, or choose Perpendicular to create a doorway. A vehicle shot follows the hull as it moves and turns, including the rotating Home2 drum. You can place one gate on Earth and the other on Mars. Travel to the second planet with the same kitten, equip again and fire the other end.

Live views share KSA’s spare camera slots. Each visible channel gets a view before spare cameras show both ends of the same link. Close extra camera windows to free them. The ring appears on the first shot, even with the HUD hidden. Keep the HUD visible for the reticle and fallback views. Partial crossings use depth occlusion and can show seams at steep angles. See [limitations](docs/known-issues.md).

## Screenshots

| [![The projector with a glowing pink tip and green enamel grip](docs/media/screen2.webp)](docs/media/screen2.webp) | [![A kitten in free fall between two cyan gates](docs/media/screen3.webp)](docs/media/screen3.webp) |
| --- | --- |
| [![A cutaway view of the helmet halfway through a gate](docs/media/screen4.webp)](docs/media/screen4.webp) | [![Two cyan gates framing opposite halves of the same face](docs/media/screen5.webp)](docs/media/screen5.webp) |
| [![A kitten peeking around the dashed rim while crossing](docs/media/screen6.webp)](docs/media/screen6.webp) | [![A kitten emerging from a pink gate between two cyan gates](docs/media/screen7.webp)](docs/media/screen7.webp) |

[Build and design](docs/overview.md) · [In-game checks](docs/game-tests.md)
