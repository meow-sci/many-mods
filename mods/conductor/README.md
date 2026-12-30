# Conductor

Control engines, lights and landing legs on your current vehicle in Kitten Space Agency. Press **Shift+T** or choose **Mods → Conductor** to open the wheel. The two panels can stay open together and remember their layouts separately. F2 hides both panels and dismisses the wheel. Shift+T is inactive until you show the game HUD again.

![An engine highlighted on the rocket and on the side and aft diagrams](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance’s Mods folder so it contains `conductor/mod.toml`. Enable **Conductor** and restart through StarMap.

## Quick switches

The bottom and left buttons act immediately and close the wheel. Any open panels stay open.

* **All lights** (bottom) shows green when any light is switched on. Click to turn them all off. Light gray means all are off. Click again to turn them all on with their existing colors and brightness settings.
* **Legs** (left) shows green when all landing legs are set to deploy. Click to retract them. Light gray means one or more legs are set to retract. Click to deploy them all. You can reverse direction during travel.

Hover either button to see what the next click will do. If the vehicle lacks that equipment, the dot stays gray and the tooltip says **Unavailable on this vehicle**.

## Engines

1. Click **Engines** at the top of the wheel. Click the center or outside the wheel, right-click, or press Escape to dismiss it.
2. Hover anywhere on an engine row. The white outline links the controls to the side and aft diagrams. A red arrow points to the part on screen, even if another part is in front of it. Rotate the camera for a clear view.
3. Click the checkbox or name to switch the engine on or off. Teal means active and amber means off. Engines that are already active when you load a vehicle are immediately editable. You can switch them off and back on before staging. Gray rows show **Not yet staged** until the engine becomes active or its stage fires. The vehicle needs full control to edit settings.
4. Drag the vertical **Master** slider left of the diagram, or scroll over it in 1% steps. This changes the same manual throttle as the game controls, from the vehicle’s minimum to 100%. It leaves ignition alone. **Auto** shows planned throttle and locks the master during automatic burns.
5. Linked engines follow the master. Drag a row slider to set a gold cap up to the current master. At 80% master, a 50% cap requests 50%. Lowering the master to 40% temporarily brings that engine down to 40%. Raising it restores the cap. Hover over the slider to see the saved cap.
6. Click **Reset** or right-click a slider to link that engine again. **Reset all limits** links every available engine on this vehicle. A 0% cap cuts the command without clearing the checkbox. Positive commands are subject to each engine’s physical minimum.

Drag the **six dots in the top-left** or the rest of the header to move the HUD. Drag the **striped bottom-right corner** to resize. In either panel, drag left to shorten the sliders while keeping the labels and diagram the same size. Keep dragging past the shortest slider width to scale the whole panel, or start with a vertical drag to scale directly. Right-click the corner to restore the original width and 100% scale. Conductor remembers the position, width and scale (60% to 180%). Scroll long lists and close with **×**.

Limits stay with the live engines when you close the panel or switch vehicles. Reloading the vehicle links every engine again. KSA saves its own active switches.

## Lights

Choose **Lights** on the right of the wheel. Click the single button under **ALL** to toggle every light. **MIX** means only some are on. Click once to switch them all off, then again to switch them all on. Click a row’s checkbox or name to switch just that group. Lights wired to the same switch share a row. Lights shows up to **eight rows** at once. Scroll over the list to see more while the master and diagram stay in place. Hover to see their locations on both diagrams and a red arrow to each light in view.

* The vertical master starts at **100%** in the center. Teal rows follow it from 0% to 500% of each light’s original intensity. Scroll for 1% steps or right-click to return to 100%.
* Drag a row to set a gold cap up to the current master. At 300% master, a linked light runs at 300% and a light capped at 100% stays at 100%. Lowering the master preserves the cap. Hover over a row slider to see its link state or saved cap.
* Drag from **0%** on the left to **100%** at the center and **500%** on the right. Right-click the row slider to relink the group without changing its color.
* Click the circular swatch to open the color picker. Changes apply immediately to every light in that row. A split swatch indicates different original colors.
* **Reset** relinks that row and restores its original colors. **Reset all** relinks every row, restores all colors and returns the master to 100%. Both leave the switches alone.

Brightness and color stay with the live vehicle until you reload it. The game still controls when lights are visible in the cabin.

![Three lights highlighted on a single switch](docs/media/screen3.webp)

![Conductor’s wheel with Engines, Lights, All lights and Legs](docs/media/screen2.webp)
