---
type: Log
title: Zoomies docs log
description: Structural changes to this bundle, newest first.
---

# Log

* 2026-12-19 - Organized the standalone rover window into seven navigable sections, added scratch build guidance, design replacement confirmation and responsive editor/flight placement. See [integration](rovers/integration.md#window).

* 2026-12-19 - Honor native editor running-gear scaling throughout geometry, mass, contact, motor ratings and visual poses. See [editor scale](rovers/physics.md#editor-scale) and [game tests](game-tests.md).
* 2026-12-19 - Moved shared cart suspension, motors, tires, meshes and atlas into Zoomies for standalone consumers.
* 2026-12-19 - Consolidated the Mods menu into the Zoomies rover window, added flight-to-editor ready-made selection and a HUD power toggle; renamed the editor category to Rovers. See [integration](rovers/integration.md) and [game tests](game-tests.md).
* 2026-12-19 - Allow native surface attachments across the rover category using the parts’ existing MeshView and chassis colliders.

* 2026-12-19 — Namespaced the [part XML contract](rovers/making-parts.md), all shipped part, mesh and texture identifiers and the editor category under Zoomies. Revalidated the asset-only sample wheel and seats and the combined Pre Game catalogue and carts.

* 2026-12-18 — Documented [cornering on soil](rovers/physics.md#cornering-on-soil) and the [native steering and recovery check](game-tests.md) on Earth, Luna and Mars.

* 2026-12-18 — Added [stock terrain-body tests](rovers/terrain-bodies.md) for positive-gravity solid bodies, native launch eligibility and Pan's microgravity traction regression.
* 2026-12-18 — Extracted the rover system, its feature set, native parts, physics, game adapter, art, historical plan and open issues from pre-game. The [original log](../../pre-game/docs/log.md) preserves prior combined-package history. Added [public contracts](contracts.md) and standalone [test guide](game-tests.md).
