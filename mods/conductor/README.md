# Conductor

Control individual engines on your current vehicle in Kitten Space Agency.

![An engine highlighted on the rocket and on the side and aft diagrams](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance’s Mods folder so it contains `conductor/mod.toml`. Enable **Conductor** and restart through StarMap.

1. In flight, press **Alt+C** or select **Mods → Conductor**. Click **Engines** at the top of the wheel. The center, right-click and Escape dismiss the wheel.
2. Hover anywhere on an engine row. The white outline links the controls to the side and aft diagrams. A red arrow points to the part on screen, even if another part is in front of it. Rotate the camera for a clear view.
3. Click the checkbox or name to switch the engine on or off. Teal means active and amber means off. Staging unlocks each row, even if the saved design already has that engine checked. Gray rows show **Not yet staged** until their stage fires. The vehicle needs full control to edit settings.
4. Drag the vertical **Master** slider left of the diagram, or scroll over it in 1% steps. This changes the same manual throttle as the game controls, within the vehicle’s minimum and current maximum. It leaves ignition alone. **Auto** shows planned throttle and locks the master during automatic burns.
5. Linked engines follow the master. Drag a row slider to set a gold cap up to the current master. At 80% master, a 50% cap requests 50%. Lowering the master to 40% temporarily brings that engine down to 40%. Raising it restores the cap. Hover over the slider to see the saved cap.
6. Click **Reset** or right-click a slider to link that engine again. **Reset all limits** links every staged engine on this vehicle. A 0% cap cuts the command without clearing the checkbox. Positive commands are subject to each engine’s physical minimum.

Drag the **six dots in the top-left** or the rest of the header to move the HUD. Drag the **striped bottom-right corner** to resize from 60% to 180%. Right-click that corner to return to 100%. Conductor remembers the position and size. Scroll long lists and close with **×**.

Limits stay with the live engines when you close the panel or switch vehicles. Reloading the vehicle links every engine again. KSA saves its own active switches.

![Conductor’s radial menu with Engines selected](docs/media/screen2.webp)
