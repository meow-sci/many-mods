---
okf_version: "0.2"
---

# Floaty McFloatface

Floaty McFloatface is a copy of the stock Mk1 pod you can see into, with zero-g indicators (tins of Dean's sardines,
yarn balls, plushies) that float and bounce around its cabin; repository-wide knowledge (build layer, releases, commits, harness)
is in [../../../docs/index.md](../../../docs/index.md).

## Orientation

* [Floaty McFloatface overview](overview.md) - What the mod adds, how the parts are built from stock XML rows, how the interior is drawn from outside, how tins are spawned as debris, the project map and how to build and check it.

## Design

* [The zero-g indicators](indicators.md) - The choosable indicators (sardine tins, yarn balls, half kiwi, great white, kiwi shark, teddy bear, Wide Dean), their sizes and the Size slider, how their original art is made by art/make_indicators.py, the XML that loads it, colliders and masses, and what was learned getting it to look right in game.
* [The cabin light and the IVA free camera](cabin.md) - How the window sets the Floaty cabins' light (on or off, brightness, colour) without touching stock pods, why it ignores the vessel's lights key, the IVA free camera shared with unscience's Kitchen Sink, and the Place Camera in IVA button.
* [The cabin view window](cabin-view.md) - How the window's Cabin View switch leases one of KSA's spare camera viewports and shows it in the mod's own console-style window looking round a Floaty cabin from ten vantage points (the < > 1..10 buttons under the picture), drag-to-look, how the pose is written each frame, and why the picture is brighter than the main view.
* [The pod swap](pod-swap.md) - How the window's Floaty Pod button rebuilds the flown vessel with a Floaty pod in place of its stock Mk1 Command Pod, or back, through the game's own save and load, keeping its kittens in their seats, and when it refuses.
* [The RCS puff buttons](rcs-puff.md) - How the window's Forward, Back, Up, Down, Left and Right buttons fire a Floaty vessel's RCS while held, in the seated kittens' frame, through the flight computer's manual translation path, and how they put the player's RCS and thrust mode settings back.
* [The hollow pod colliders](colliders.md) - Why the pod needs its own collider set, how gen_colliders.py fits convex pieces to the padded walls and the aft wall, the kitten head and body hulls, bulkheads, floor and props, the pod frame, and what check_assets.py checks.

## Validation

* [KSA 2026.12.16.6121 compatibility review](ksa-6121-compatibility.md) - What the KSA 6067 to 6121 upgrade changed for Floaty McFloatface (the RCS puff's no-signal check), what was re-verified and what was checked offline and in game.
* [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) - What the KSA 5949 to 6067 upgrade changed for Floaty McFloatface (the RCS puff now follows the comms signal rule; colliders, cabin view, pod swap, spawning and lights re-verified from source), what was checked offline and in game, and what is still unchecked.

* [Testing Floaty McFloatface in the game](game-tests.md) - The test vehicles, the floaty.* bridge commands and what the sardines, indicators, cabin, puff, cabin-view, swap and messages scenarios check.
