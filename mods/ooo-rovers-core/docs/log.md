---
type: Log
title: OutOfOptions docs log
description: Structural changes to this bundle, newest first.
---

# Log

* 2026-12-30 - Documented [control point selection](rovers/integration.md#keys-while-a-rover-is-controlled-switched-on-controllable-and-the-map-is-not-open) and mixed lander input checks.

* 2026-12-30 - Documented [growing tire strips](rovers/integration.md#looks) and the [six-wheel creep test](game-tests.md#tire-tracks).

* 2026-12-30 - Documented [core launch defaults and native game snapshots](rovers/integration.md#saving) and the [save checks](game-tests.md#custom-rover-saves).

* 2026-12-30 - Updated the [prebuilt contract](contracts.md#asset-only-prebuilt-rovers) and [game checks](game-tests.md) for stock vehicle registration and launch.

* 2026-12-30 - Documented [track ownership](overview.md#track-ownership) and the [joint terrain checks](game-tests.md#track-ownership).

* 2026-12-27 - Documented [part and vehicle persistence](rovers/integration.md#saving) and [custom rover save tests](game-tests.md#custom-rover-saves) for issue #64.

* 2026-12-24 - Added floors in orbit: [integration](rovers/integration.md#floors-in-orbit), [physics](rovers/physics.md#floors-that-move) and [R24](rovers/known-issues.md#r24-limits-of-driving-on-a-floor-in-orbit).
* 2026-12-22 - Added driving, mount and lamp scenarios for the Earth and Mars Baja and raised the official catalogue to nine designs. See [game tests](game-tests.md) and the asset pack's [Baja trucks](../../ooo-rovers/docs/rovers/baja-trucks.md).

* 2026-12-22 - Rover parts can name their own [sounds](rovers/making-parts.md#sounds) in XML; the default sound ids are public. See [contracts](contracts.md#the-part-data-line).
* 2026-12-22 - Added rover sounds and their concept, [sounds](rovers/sounds.md), with a Sound page in the rover window and two scenarios.
* 2026-12-20 - Aligned rover inspection camera signatures with the Out of Alignment Rovers console (`OOO-OAR`). The shared camera layout and viewport ownership are unchanged.
* 2026-12-20 - Added the experimental wheel-dust visual effect, global settings page and Earth/Luna scenario. See [integration](rovers/integration.md#wheel-dust).

* 2026-12-19 - Split the part-free core and official asset pack, adopted the Out of Options family names, and registered ready-made vehicles using KSA native content XML. See [contracts](contracts.md).

* 2026-12-19 - Organized the standalone rover window into seven navigable sections, added scratch build guidance, design replacement confirmation and responsive editor/flight placement. See [integration](rovers/integration.md#window).

* 2026-12-19 - Honor native editor running-gear scaling throughout geometry, mass, contact, motor ratings and visual poses. See [editor scale](rovers/physics.md#editor-scale) and [game tests](game-tests.md).
* 2026-12-19 - Moved shared cart suspension, motors, tires, meshes and atlas into OutOfOptions for standalone consumers.
* 2026-12-19 - Consolidated the Mods menu into the OutOfOptions rover window, added flight-to-editor ready-made selection and a HUD power toggle; renamed the editor category to Rovers. See [integration](rovers/integration.md) and [game tests](game-tests.md).
* 2026-12-19 - Allow native surface attachments across the rover category using the parts’ existing MeshView and chassis colliders.

* 2026-12-19 — Namespaced the [part XML contract](rovers/making-parts.md), all shipped part, mesh and texture identifiers and the editor category under OutOfOptions. Revalidated the asset-only sample wheel and seats and the combined Pre Game catalogue and carts.

* 2026-12-18 — Documented [cornering on soil](rovers/physics.md#cornering-on-soil) and the [native steering and recovery check](game-tests.md) on Earth, Luna and Mars.

* 2026-12-18 — Added [stock terrain-body tests](rovers/terrain-bodies.md) for positive-gravity solid bodies, native launch eligibility and Pan's microgravity traction regression.
* 2026-12-18 — Extracted the rover system, its feature set, native parts, physics, game adapter, art, historical plan and open issues from ooo-launch-complex. The [original log](../../ooo-launch-complex/docs/log.md) preserves prior combined-package history. Added [public contracts](contracts.md) and standalone [test guide](game-tests.md).
