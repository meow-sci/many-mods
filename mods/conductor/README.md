# Conductor

Control engines and lights on your current vehicle in Kitten Space Agency. Press **Alt+C** or choose **Mods → Conductor** to open the wheel. The two panels can stay open together and remember their layouts separately.

![An engine highlighted on the rocket and on the side and aft diagrams](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance’s Mods folder so it contains `conductor/mod.toml`. Enable **Conductor** and restart through StarMap.

## Engines

1. Click **Engines** at the top of the wheel. The center, right-click and Escape dismiss the wheel.
2. Hover anywhere on an engine row. The white outline links the controls to the side and aft diagrams. A red arrow points to the part on screen, even if another part is in front of it. Rotate the camera for a clear view.
3. Click the checkbox or name to switch the engine on or off. Teal means active and amber means off. Staging unlocks each row, even if the saved design already has that engine checked. Gray rows show **Not yet staged** until their stage fires. The vehicle needs full control to edit settings.
4. Drag the vertical **Master** slider left of the diagram, or scroll over it in 1% steps. This changes the same manual throttle as the game controls, from the vehicle’s minimum to 100%. It leaves ignition alone. **Auto** shows planned throttle and locks the master during automatic burns.
5. Linked engines follow the master. Drag a row slider to set a gold cap up to the current master. At 80% master, a 50% cap requests 50%. Lowering the master to 40% temporarily brings that engine down to 40%. Raising it restores the cap. Hover over the slider to see the saved cap.
6. Click **Reset** or right-click a slider to link that engine again. **Reset all limits** links every staged engine on this vehicle. A 0% cap cuts the command without clearing the checkbox. Positive commands are subject to each engine’s physical minimum.

Drag the **six dots in the top-left** or the rest of the header to move the HUD. Drag the **striped bottom-right corner** to resize from 60% to 180%. Right-click that corner to return to 100%. Conductor remembers the position and size. Scroll long lists and close with **×**.

Limits stay with the live engines when you close the panel or switch vehicles. Reloading the vehicle links every engine again. KSA saves its own active switches.

## Lights

Choose **Lights** on the right side of the wheel. Click the single button under **ALL** to toggle every light. **MIX** means only some are on. Click once to switch them all off, then again to switch them all on. Click a row’s checkbox or name to switch just that group. Lights wired to the same switch share a row. Hover to see their locations on both diagrams and a red arrow to each light in view.

* The vertical slider limits brightness across the vehicle. It starts at **500%** so all row settings are available. Drag down to dim brighter lights, scroll for 1% steps, or right-click to remove the limit. The center is **100%**.
* A light set to 80% stays at 80% under a 150% limit. One set to 300% shines at 150% until you raise the limit again. Hover over a capped slider to see its saved setting. New row adjustments stop at the master limit.
* Drag from **0%** on the left to **100%** at the center and **500%** on the right. Each light uses its own original intensity. Right-click the slider to restore brightness.
* Click the circular swatch to open the color picker. Changes apply immediately to every light in that row. A split swatch indicates different original colors.
* **Reset** restores each light’s own brightness and color. **Reset all** restores every light and returns the master limit to 500%. Both leave the switches alone.

Brightness and color stay with the live vehicle until you reload it. The game still controls when lights are visible in the cabin.

![Three lights highlighted on a single switch](docs/media/screen3.webp)

![Conductor’s radial menu with Lights selected](docs/media/screen2.webp)
