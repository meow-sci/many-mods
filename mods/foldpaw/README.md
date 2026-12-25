# Foldpaw

A paired-gate projector for Kitten Space Agency. It fits in an EVA kitten's right paw. The luminous coils show the next shot.

![Foldpaw on Mars](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance's Mods directory so that `foldpaw/mod.toml` is directly inside it. Enable Foldpaw and start with an EVA kitten under your control.

1. Press **P** to equip. Point at terrain or a visible surface, including rocks, vehicle hulls and decks. There is no minimum or maximum shot distance.
2. Press the **left mouse button** to place the selected end flat against the surface. Hold and drag up to stand the gate on its wide bottom edge. A quarter turn snaps at **90°**. Right-click swaps between solid and dashed rims and right-drag moves the camera.
3. Press **G** to edit a live gate on the selected channel. Point at a specific gate on that channel to pick it. Away from both gates, **G** returns to the last one you edited or fired. Click **Switch** to edit the other end without changing your next shot. The white outline marks the selected rim. With just one gate the button reads **Single**.
   - Drag any adjustment vertically. Release to keep it or press **Escape** to cancel.
   - **Move X** slides across the gate. **Move Y** slides along its height. Drag up for right or up as seen from the glowing front, down for the reverse. The gauge shows metres from where you started. Repeat for more than 2 m.
   - **Pivot** turns about the bottom edge, **Tilt** turns about the gate’s upright axis, and **Size** adjusts that end from **50% to 500%**.
4. Place the other end at least 1.69 m from the first at default size. Walk, jump, fall or drive through either gate from the glowing front. The back shows only mist and sparks. A gray reticle means the shot is unavailable.
5. Fire again to replace the indicated gate. **P** stows the gun and leaves the gates active. **O** clears your gates on the selected channel, even while stowed.

The HUD **− / +** buttons change the pair together in ten percentage point steps. Re-equipping resets this preset to 100%. Use **Mods > Foldpaw** to set the opening and closing time (100–1,000 ms, default 250 ms) and ring transparency (0–100%, default 50%). Both settings persist in the game instance. While equipped, G takes the place of EVA supplies.

## Shared channels

Every kitten starts on **Channel 0**. Click the channel number on the HUD to choose another. Each channel has one color. Its row shows a solid or dashed trapezoid for each live gate. The HUD label, reticle and gun coils show the next shot. Press **G** after switching channels to adjust the new selection. If the channel is empty, a hint appears and the other channels stay untouched.

Guns on the same channel share a pair. One kitten can place the first end and a second kitten can finish the link. Either can move either end. The kitten who fired the latest shot at an end owns that end for clearing. If you clear your half of a shared link, the other gate stays in place and the gun selects the missing end.

| Channel | Color |
| --- | --- |
| 0 | Hot pink |
| 1 | Cyan |
| 2 | Yellow |
| 3 | Bright red |

## Traversal

At 100%, a gate is 2.125 m tall, 1.4375 m across the top and 1.725 m across the bottom. The crossing area scales with the opening. Aim the center of a wide rover through it.

Switching channels, vehicles or kittens leaves every pair working. EVA kittens and vehicles in active physics can travel through either gate. Drive the center of the vehicle through the opening from the front. Even a wide rover transfers as a whole when its center crosses. Leave space on both sides, since solid objects still block vehicles. Saves keep the pairs, channel selections and next shots in `foldpaw.json` beside `universe.xml`.

The gate sits just outside the surface. On a wall, aim about a metre above the floor to walk through. On a deck, click below you to fall through or drag up to make a doorway. A vehicle shot follows the hull as it moves and turns, including the rotating Home2 drum. You can place one gate on Earth and the other on Mars. Travel to the second planet with the same kitten, equip again and fire the other end.

Live views share KSA’s spare camera slots. Each visible channel gets a view before spare cameras show both ends of the same link. Close extra camera windows to free them. The ring appears on the first shot, even with the HUD hidden. Keep the HUD visible for the reticle and fallback views. Partial crossings use depth occlusion and can show seams at steep angles. See [limitations](docs/known-issues.md).

[Build and design](docs/overview.md) · [In-game checks](docs/game-tests.md)
