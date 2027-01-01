# Magic Legs

The stock medium landing leg now has a working shock absorber. Each foot responds to the terrain under it. A foot that touches first can pitch the craft, and the heavier side can settle lower. Watch the piston slide into the bore as the load comes on.

A lander resting on at least three loaded pads on terrain can go on rails after one quiet second. This frees up time warp. Adjusting suspension on the controlled lander wakes it so you can still level it after touchdown.

## Marks on the ground

Lift off to see where each foot pressed into the soil. A hull strike digs a rough gouge and a skid leaves
a furrow along the path of travel. A vessel can leave marks without any landing legs. On a rover, the legs and hull
still leave marks. Rovers Core handles the tires and One Small Step handles EVA footprints. Magic Legs saves its latest 2,048 marks per world.

[View the texture sheet](docs/media/vehicle-marks.png) or read [how the marks work](docs/marks.md).

## Install

Replace the old `magic-legs` folder under `Documents/My Games/Kitten Space Agency/mods/` with the folder from the ZIP, enable it and **launch through StarMap 0.5.4**. Your existing craft use the same stock parts. There is no rover dependency. Launching without StarMap loads only the 65 MPa XML patch.

## Tune a landing

Open **Mods > Magic Legs > Settings** for the base values used by all vessels this session. **Restore defaults** resets those values. Use **Mods > Magic Legs > Suspension HUD** to show or hide the flight controls. The HUD starts enabled and appears with deployed medium legs.

* If the craft sits too low, increase **Spring**. For more room to stop, increase **Travel** before touchdown. Shortening loaded legs can put them on the hard stops.
* Increase **Compression** if you run out of travel. Watch peak force, since stiff damping can overload the first foot down. Increase **Rebound** if the vessel bounces.
* **Grip** controls sliding. Very high grip can tip a lander that still has sideways speed.
* **Crash limit** defaults to 65 MPa. At standard scale, the default 40 cm² effective load area gives 260 kN per strut. **Strut details** exposes that area, gas compression, oil drag and the relief valve. Rigid collisions still go through KSA's impact calculation.

Aim for a gentle descent with little sideways speed. These are game settings, not a guaranteed safe speed for every mass or slope. A mod that also changes the same stock part can affect the result.

## Level your vessel

The left map looks down on the craft, centred on its mass. Hover over a number or row to locate the foot. The right dot points to the low side in the same view. F is positive toward the top of the map and R toward the right. The ring changes scale as you get closer to level.

* **Compression** shows the percentage of available travel used. **Force** shows the current load on that leg in kilonewtons (kN). The four interactive capsules control the suspension settings. The top pair is green **S** for spring and blue **D** for damping. The bottom pair is orange **C** for compression and purple **R** for rebound. The number is the effective setting. The fill runs from 0% to 200%, so 100% is halfway. Light grey shows the unused range. Gold marks an override, even when capped.
* Click or drag a meter to set it directly. **Master** sets the vessel limits. Each leg follows them independently until you adjust it. Click the leg number, readings or map marker to highlight that foot. Hover over the readings for travel, rated load and peak force.
* Spring sets resting height. Damping limits resistance in both directions. Compression resists shortening on touchdown and rebound resists extension afterward. Master C and R follow master D by default. A leg's C and R cannot exceed either its damping or the corresponding vessel limit. Lowering a limit caps existing overrides. Raising it restores them.
* Right-click one meter to relink it. Master S and D reset to 100%. Click the **×** on a modified row to clear just that row. The master × restores vessel defaults and preserves individual adjustments. **Reset all** clears every override on the vessel.
* To level a stationary craft, increase spring on the low side if the master allows it, or soften the high side. Give the shocks time to settle. Damping changes how quickly they move. Use Ctrl+wheel for one percentage point at a time.
* Drag the upper-left grip to move the HUD. Drag the lower-right grip sideways for shorter meters or diagonally to scale. Right-click the resize grip to restore the default size. Only layout is saved. Adjustments require vessel control and last for the lifetime of the live parts and vessel.

See [the physics and sources](docs/suspension.md) and [test coverage](docs/game-tests.md).
