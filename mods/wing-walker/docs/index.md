---
okf_version: "0.2"
---

# Wing Walker

Wing Walker adds native external crew seats (External Seat, Standing Mount) to KSA; repository-wide knowledge (build layer, releases, commits, harness) is in [../../../docs/index.md](../../../docs/index.md).

## Orientation

* [Wing Walker overview](overview.md) - What Wing Walker does, its project map, payload, how it starts up under StarMap, and how to build and check it from the repository root.

## Design and compatibility

* [Wing Walker game integration scope](scope/wing-walker.md) - Every KSA integration point Wing Walker depends on (Harmony targets, reflected fields, native part/seat XML, art bindings) and what each KSA update review found.
* [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) - What changed in KSA from 5949 to 6067 that affects Wing Walker (vessel reflection probe seat flag, native exact-seat boarding, denser meals, deferred shading), how it was fixed, what was verified offline and what needs in-game testing.
* The upgrade checklist and every game touchpoint: [docs/upgrade-ksa/mods/wing-walker.md](../../../docs/upgrade-ksa/mods/wing-walker.md) (repository corpus).

## Validation

* [Wing Walker validation plan](plans/WING_WALKER.md) - Implementation evidence and the pending native (in-game) acceptance checks for External Seat and Standing Mount, recorded while Wing Walker was part of unscience.
