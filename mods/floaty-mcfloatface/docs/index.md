---
okf_version: "0.2"
---

# Floaty McFloatface

Floaty McFloatface is a copy of the stock Mk1 pod you can see into, with loose tins of Dean's sardines that float and
bounce around its cabin like a zero-g indicator; repository-wide knowledge (build layer, releases, commits, harness)
is in [../../../docs/index.md](../../../docs/index.md).

## Orientation

* [Floaty McFloatface overview](overview.md) - What the mod adds, how the parts are built from stock XML rows, how the interior is drawn from outside, how tins are spawned as debris, the project map and how to build and check it.

## Design

* [The hollow pod colliders](colliders.md) - Why the pod needs its own collider set, the shapes gen_colliders.py writes (hull ring, bulkheads, floor, props), the pod frame, and what check_assets.py checks.

## Validation

* [Testing Floaty McFloatface in the game](game-tests.md) - The test vehicle, the floaty.* bridge commands and what the sardines scenario checks.
