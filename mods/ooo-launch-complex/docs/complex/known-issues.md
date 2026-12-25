---
type: Known Issues
title: Launch complex known issues
description: Open faults and postponed work of the launch complex, each with how to see it, what is known, the files and the next step.
tags: [launch-complex, issues, ooo-launch-complex]
generated: { by: claude-code, at: 2026-12-16T18:00:00Z }
status: stable
---

# Launch complex: open issues

State of 2026-12-16. Take one, fix it, prove it, and delete its entry in the same commit ([how the lists are kept](../known-issues.md)).
Pictures: `ksa-agent shots complex-art --sheet` (names in brackets below are its shots). Art sources are in `art/complex`,
built by `make.ps1`; after a texture change run `make.ps1 -Stage textures`.

**Intermittent cart launch at the LC-1 ramp crest**
* See: a reported cart was thrown high into the air while driving across the flickering asphalt-to-concrete seam.
* Known: overlapping deck, ramp and bank statics and coplanar tops were confirmed. The rebuilt geometry passes the targeted art check
  and all five native drives in `complex-cart-ramp`. The original launch impulse did not reproduce in the baseline straight ascents.
* Next: if the impulse occurs again, record a saved game and the approach direction, then inspect the wheel and chassis contact traces.

**Reported uncrewed Polaris cart breakup while reversing from its plaza bay**
* Known: the original parking slab overlapped the paver collider 5 mm below its visible surface. All three carts shared this
  geometry, and all 384 affected support samples had duplicate solids. The extra slab has been removed.
* The original breakup did not recur in the unprotected, uncrewed reverse scenario with the native control override enabled.
  If the symptom returns, capture the game version, log, control override state and the vehicle's pre-failure save.

## Light

**Lamps still burn out to white in the Astronaut Hall and the Science Center** (`night-astronaut-hall`, `night-science`)
* See: white balls over the training stairs and beside the CLEAN ROOM sign, the pool's white wall without any shading,
  a white glow at the Science Center's entrance canopy.
* Known: a spot light close to a pale surface saturates it, and the game's bloom makes a ball of it. Moving the light's origin away
  from its fitting and shining down cured the VAB, the atrium and Mission Control (art page, "Lamps near their fittings").
* Files: `m_crew.py` and `crew_*.py`, `m_science.py`. Next: the same move for the lamps at the stairs, pool and clean room canopy; lower the pool floods.

**Dark places at night** (`night-mc-back`, `night-crew-outside`, `night-mc-steps`)
* See: outside behind Mission Control and round the Astronaut Hall almost black; the atrium floor between entrance and desk is dim; the engine site is darker than it needs to be.
* Known: no lamps stand there; the light list is already long. Files: `grounds_lights.py`, `m_admin.py`. Next: two or three wide, weak
  lights each, then compare the frame time on `night-plaza` (`complex-night`) with lights on and off.

**Dusk looks like night** (`dusk-plaza`, `dusk-air`)
* See: at 17.6 h the sky is already black and only our lamps light the site. Next: first find out whether the sun is simply down at that
  hour (`complex.sun` returns the height); if so take the dusk pictures earlier. Lights come on below 6 degrees of sun.

**The editor in the VAB always shows night**
* See: open the editor at any hour. By design: the game edits at a point near the Sun, so `VabRoom.PutSunUnderFloor`
  (`complex/game/Editor/VabRoom.cs`) hides the Sun under the floor and the hall's lamps light the craft. Asked about, not asked to change.
* Next, if wanted: choose the sun's direction from the site's hour when the editor opens; mind the glare at less than 130 solar radii.

## Models and textures

* **Rail tops** (`day-railway`): `RailHead` (polished steel) belongs on the rails' top faces, which still use rail steel. `m_railway.py`, `m_pad.py`.
* **Flat paint**: white steel and painted walls have no relief, the maps were too faint to keep. Next: stronger orange peel and weld seams in
  `surfaces/`, 1024 px, then take them out of `surfaces/shared.json`.
* **Admin**: the darker path in the atrium floor can hardly be seen (`admin_art.py`).
* **Other directional textures.** The garden island seats (`admin_garden.py`) and outdoor benches along the
  domes (`shells_entrance.py`) still use site axes. Inspect the long edges from close up before adapting
  `kit.oak_boards` to these curved pieces. Check the changing width of the elliptical seats at the joints.
  The VAB gallery and lower tower landings also show an 8° grating offset in the mesh. Compare a view at
  the gallery rail and one at the transition to the repeated tower flights before extending the local projection
  in `m_vab.py`. The repeated flights already use local axes.
* **Astronaut Hall**: walls have no trim; station numbers and umbilicals were never judged in a picture (`crew_*.py`).
* **Science Center**: the Builds atlas was not baked again with the `scuff` and `low` surfaces, so the half-built rovers look too clean (`bake.py`).
* **Engine site** (`day-engines`): no small piping, cables or blast doors; the bunker's berms are hard hulls (`m_engines.py`).
* **Bubbles**: caps of cut cells and slots where three members meet (`m_shells.py`).

## Texture slots

**The game stops after about 22 pictures at scale 2 in one run** (KSA 2026.12.16.6121)
* See: launch with `ooo-rovers-core,ooo-launch-complex` and take pictures with `"scale": 2`. The 23rd ends the game: "FreeListIndexPool is
  full, and is not allowed to grow" in `BindlessTextureLibrary.AddTexture`, then a fatal error in `Program.Dispose` that hides it.
* Known: a fault of the game. `AtmosphereRenderer.DestroyFrameResources` does not free `PrefilteredSkyLutBindlessHandle`, so every
  renderer rebuild loses slots, and a picture at scale 2 rebuilds twice: 10 slots each, whatever mods are loaded. The table has 1024. Taken
  at the start: 532 without our parts, 634 with the rover core and pack, 798 with the launch complex too. The code is the same in
  2026.12.7.6067, where `complex-trench-smoke` passed with its 21 pictures at scale 2 on 2026-12-21; the count there was not measured.
* A player loses about 5 slots per rebuild (by calculation), so some 45 changes of window size or graphics settings in one session. Not tried.
* `complex-trench-smoke` now takes its pictures at scale 1. In other lists keep to 20 pictures at scale 2 per game start.
* Next: report it to the game's developers; check `DestroyFrameResources` on the next build.

## Function and proof

* **`rover-editor-four` stops at `pose.spawnBottom`** (-0.280 and -0.277 on 2026.12.16.6121, limit -0.25). It passed at 0.024 on 2026-12-17, before
  the rover pack was remade. `complex-proving-hauler` dropped alike, from 0.034 to -0.259 on 2026.12.7.6067 ([game tests](../game-tests.md#proving-grounds-stress-drives)),
  so the new parts' bounds are the likely reason, not the game. The rover lands upright at its place; a copy without this check passed all 129 steps. Next: measure the bounds
  against the wheels' lowest point, then correct the parts or let the owner set the limit.
* **`rover-editor-six` stops with 5 of 6 wheels touching after braking** (three of three runs on 2026.12.16.6121). It lands on six. One middle wheel carries
  nothing at rest; a copy without this check passed all 127 steps. No run on 2026.12.7.6067 was found, so whether it is new is not known. Next: run it with a 2026.12.7.6067
  game, then compare the wheel loads at rest.
* **`complex-editor` stops at step 87** (`h3.parts` has no second part) on 2026.12.16.6121, three of three runs on 2026-12-24, also without that day's change to `VabRoom`: the scripted
  press on the end of the lying tank does not attach the held tank there. The steps before it (the hall, the camera kept inside, the fixed origin) pass. Whether a hand on the mouse
  attaches it was not checked. Next: look at the window at step 84, then at what `VehicleEditor` wants of the pointer on this build.
* **Run `complex-walk-full` with no other game starting**: the game drops held keys when its window loses the focus (`Program.OnFocus`), and the kitten
  stops on open paving as "stuck". Seen twice on 2026-12-24, each time in another place; alone the same route arrives.
* **No walk route is tested** through the Science Center's airlock and labs, up to the deck of engine stand 1 or into its bunker. Next: add routes to
  `check.py` and `complex-walk-full`, run `tests/game/walk-joints.py`.
* **Engine testing** is scenery; stands have the places `engine-stand-1` to `-3`. The LC-1 flame trench effect uses native solid-motor exhaust state. KSA's secondary viewports currently omit the native volumetric trail pass, and the stock airborne plume retains its original behavior.
* **A system without Earth is untested**: KSA itself stops at the start when no body has an ocean (seen on 2026.12.7.6067 in `OceanRenderer.CreateCullingIndexBuffers`, the same code in 2026.12.16.6121).
  Our answer there is "no site" (`LaunchComplexSystem.TryGetSite`).
* **The game can stop when the editor opens on a craft just spawned**: `Collection was modified` in `SequencePerformanceList.Compute`, twice on
  2026-12-16 in test runs. A worker walks the parts while the main thread changes them (`Program.cs`, `_sequencePerformanceJob`); none of our code is in
  the stack, but whether our editor patches make it likelier was not checked. Next: repeat steps 0 to 6 of `complex-editor` with the site switched off, many times.
