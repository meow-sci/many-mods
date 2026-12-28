# Conductor

Control individual engines on your current vehicle in Kitten Space Agency.

![An engine highlighted on the rocket and on the side and aft diagrams](docs/media/screen1.webp)

Extract the release ZIP into your StarMap instance’s Mods folder so it contains `conductor/mod.toml`. Enable **Conductor** and restart through StarMap.

1. In flight, press **Alt+C** or select **Mods → Conductor**. Click **Engines** at the top of the wheel. The center, right-click and Escape dismiss the wheel.
2. Hover anywhere on an engine row. The white outline links the controls to the side and aft diagrams. A red arrow points to the part on screen, even if another part is in front of it. Rotate the camera for a clear view.
3. Click the checkbox or name to switch the engine on or off. Teal means active and amber means off. Staging unlocks each row, even if the saved design already has that engine checked. Gray rows show **Not yet staged** until their stage fires. The vehicle needs full control to edit settings.
4. Drag a slider to scale that engine’s throttle command. At 80% main throttle, a 50% limit requests 40%. Zero cuts the burn without clearing the checkbox. KSA still applies the engine’s minimum throttle to positive commands.

Drag the **six dots in the top-left** or the rest of the header to move the HUD. Drag the **striped bottom-right corner** to resize from 60% to 180%. Right-click that corner to return to 100%. Conductor remembers the position and size. Scroll long lists and close with **×**.

Limits stay with the live engines when you close the panel or switch vehicles. Reloading the vehicle resets limits to 100%. KSA saves its own active switches.

![Conductor’s radial menu with Engines selected](docs/media/screen2.webp)
