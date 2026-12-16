---
type: Known Issues
title: Launch complex known issues
description: Open faults and postponed work of the launch complex, each with how to see it, what is known, the files and the next step.
tags: [launch-complex, issues, pre-game]
generated: { by: claude-code, at: 2026-12-16T18:00:00Z }
status: stable
---

# Launch complex: open issues

State of 2026-12-16 (after the art pass, commit 56b3cdb). Take one, fix it, prove it, and delete its entry in the same commit ([how the lists are kept](../known-issues.md)).
Pictures: `ksa-agent shots complex-art --sheet` (names in brackets below are its shots). Art sources are in `art/complex`,
built by `make.ps1`; after a texture change run `make.ps1 -Stage textures`.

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
* **Astronaut Hall**: walls have no trim; station numbers and umbilicals were never judged in a picture (`crew_*.py`).
* **Science Center**: the Builds atlas was not baked again with the `scuff` and `low` surfaces, so the half-built rovers look too clean (`bake.py`).
* **Engine site** (`day-engines`): no small piping, cables or blast doors; the bunker's berms are hard hulls (`m_engines.py`).
* **Bubbles**: caps of cut cells and slots where three members meet (`m_shells.py`).
* **Triangles**: 693,000 over all models, 13 % less than before; the owner asked for less where it does not show. Most are boxes (beams, treads, rails):
  their hidden faces stay because `check.py` wants closed shells. Next: let `check.py` accept open shells for named static members, or merge members.

## Function and proof

* **No walk route is tested** through the Science Center's airlock and labs, up to the deck of engine stand 1 or into its bunker. Next: add routes to
  `check.py` and `complex-walk-full`, run `tests/game/walk-joints.py`.
* **Horizontal building**: in `complex-editor` a tank held near the first tank's end did not snap to it (`h3.parts.1.x.2` is -0, optional step 64). Turning
  and placing work. Not known whether the scenario's pointer misses the node or the snap fails; try by hand first (`complex/game/Editor/BuildDirection.cs`).
* **Frame cost after the art pass was not measured.** Next: `complex-night` and `complex-vab-night` record frame times; write them into the art page.
* **No engine smoke in the flame trench**, accepted by the owner for now. **Engine testing** is scenery; stands have the places `engine-stand-1` to `-3`.
* **A system without Earth is untested**: KSA 2026.12.7.6067 itself stops at the start when no body has an ocean (`OceanRenderer.CreateCullingIndexBuffers`).
  Our answer there is "no site" (`LaunchComplexSystem.TryGetSite`).
* **The game can stop when the editor opens on a craft just spawned**: `Collection was modified` in `SequencePerformanceList.Compute`, twice on
  2026-12-16 in test runs. A worker walks the parts while the main thread changes them (`Program.cs`, `_sequencePerformanceJob`); none of our code is in
  the stack, but whether our editor patches make it likelier was not checked. Next: repeat steps 0 to 6 of `complex-editor` with the site switched off, many times.
