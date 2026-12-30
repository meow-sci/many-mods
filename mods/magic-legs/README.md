# Magic Legs

The stock medium landing leg now has a working shock absorber. Each foot responds to the terrain under it. A foot that touches first can pitch the craft, and the heavier side can settle lower. Watch the piston slide into the bore as the load comes on.

## Install

Replace the old `magic-legs` folder under `Documents/My Games/Kitten Space Agency/mods/` with the folder from the ZIP, enable it and **launch through StarMap 0.5.4**. Your existing craft use the same stock parts. There is no rover dependency. Launching without StarMap loads only the 65 MPa XML patch.

## Tune a landing

Open **Mods > Magic Legs**. Changes apply to all vessels for this session. **Restore defaults** resets the controls. Each deployed leg on your controlled vessel shows stroke, current load and peak load since deployment.

* If the craft sits too low, increase **Spring**. For more room to stop, increase **Travel** before touchdown. Shortening loaded legs can put them on the hard stops.
* Increase **Compression** if you run out of travel. Watch peak force, since stiff damping can overload the first foot down. Increase **Rebound** if the vessel bounces.
* **Grip** controls sliding. Very high grip can tip a lander that still has sideways speed.
* **Crash limit** defaults to 65 MPa. At standard scale, the default 40 cm² effective load area gives 260 kN per strut. **Strut details** exposes that area, gas compression, oil drag and the relief valve. Rigid collisions still go through KSA's impact calculation.

Aim for a gentle descent with little sideways speed. These are game settings, not a guaranteed safe speed for every mass or slope. A mod that also changes the same stock part can affect the result.

See [the physics and sources](docs/suspension.md) and [test coverage](docs/game-tests.md).
