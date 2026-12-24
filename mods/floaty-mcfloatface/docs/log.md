# Update log

## 2026-12-24
* **Create**: [KSA 2026.12.16.6121 compatibility review](ksa-6121-compatibility.md); [RCS puff](rcs-puff.md) follows the game's single no-signal tier; [cabin view](cabin-view.md) re-checked.

## 2026-12-11
* **Update**: [KSA 6067 compatibility review](ksa-6067-compatibility.md), [game tests](game-tests.md): in-game results on 6067; the `puff` scenario releases its back-puff teddy further aft.
* **Create**: [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md); the game touchpoints moved to the repository's `docs/upgrade-ksa/mods/floaty-mcfloatface.md` ([overview](overview.md) and `AGENTS.md` point there).
* **Update**: [RCS puff](rcs-puff.md), [game tests](game-tests.md): the puff follows the comms rule (no translation for a probe-flown vessel without signal); `floaty.puff` returns `canTranslate` and `authority`.
* **Update**: [colliders](colliders.md), [cabin view](cabin-view.md): re-checked against KSA 2026.12.7.6067 (host-only `_Col` meshes, mesh colliders in the GPU mesh buffers; secondary viewports still forward-shaded).

## 2026-12-10
* **Update**: [indicators](indicators.md): art/save_blend.py and models/kiwi-shark.blend.
* **Update**: [indicators](indicators.md): the kiwi shark reshaped (shark tail for legs, a flatter kiwi face swelling into a green muzzle with a painted grin, a smaller dorsal further back); its hulls are now body, tail and dorsal.
* **Update**: [indicators](indicators.md): the owner's order for the Indicator list; Wide Dean is the default.
* **Update**: [pod swap](pod-swap.md): the window's region is now called Capsule.
* **Update**: [cabin view](cabin-view.md): a help line under the view buttons.
* **Update**: [overview](overview.md), [cabin view](cabin-view.md), [game tests](game-tests.md): the window's View switches removed (their defaults kept), the switch renamed Show Cabin Viewport Window.
* **Update**: [The cabin light and the IVA free camera](cabin.md): Place Camera in IVA's new framing, across at the spawn point.
* **Update**: [The cabin view window](cabin-view.md): `<` and `>` first in the button row.
* **Update**: [The cabin view window](cabin-view.md): its body never scrolls; the picture leaves the button row's measured height.
* **Update**: [overview](overview.md), [indicators](indicators.md), [colliders](colliders.md), [game tests](game-tests.md): one spawn point between the windows, a looser check and a fanned release push; the `messages` scenario releases sixteen.
* **Update**: [game tests](game-tests.md): the `messages` scenario; footer messages fade after 2 s; why the windows pass `NoScrollbar`.
* **Create**: [The pod swap](pod-swap.md); **Update**: [The cabin view window](cabin-view.md) (the mod's own console-style window with the view buttons under the picture, drag-to-look, why it is brighter), [overview](overview.md), [game tests](game-tests.md): `floaty.swap`, `floaty.view.cabin` `yaw`/`pitch`, the `stock-pod-rcs` test vehicle and the `swap` scenario.
* **Update**: [The zero-g indicators](indicators.md): Wide Dean's brim shallower and pulled back along the top, the face bulging more and showing its forehead.
* **Create**: [The cabin view window](cabin-view.md); **Update**: [overview](overview.md), [game tests](game-tests.md): `floaty.view.cabin` and the `cabin-view` scenario.
* **Update**: [The zero-g indicators](indicators.md): Wide Dean's brim thinner and sunk, the face bulging forward, so it is lit from more directions.
* **Create**: [The RCS puff buttons](rcs-puff.md); **Update**: [overview](overview.md), [game tests](game-tests.md): `floaty.puff`, the `floaty-pod-rcs` test vehicle and the `puff` scenario.
* **Update**: [The zero-g indicators](indicators.md), [overview](overview.md), [game tests](game-tests.md): Wide Dean, an astronaut plushie with an ultra-wide helmet and an inset photo face; `art/wide_dean_preview.py`.
* **Update**: [The hollow pod colliders](colliders.md): coarser wall and aft pieces (152 for 369, up to 8 cm proud of the padding, 20 cm on the aft wall), two spawn points moved.
* **Update**: [The hollow pod colliders](colliders.md): wall and aft-wall pieces fitted to the stock interior by ray casting (convex hulls in a host-only GLB), kitten head and body hulls measured from the seated model, five spawn points; [game tests](game-tests.md): `floaty.crew`, `floaty.camera` `at`/`look`/`up`.
* **Update**: [The zero-g indicators](indicators.md), [game tests](game-tests.md): plushies and yarn drawn 1.3x by their XML (colliders moved onto the subparts), sardines unchanged; the Size slider (0.1 to 3) scales each release.
* **Update**: [The zero-g indicators](indicators.md): the great white's fins get atlas slices sized to their span (the tail lobes' texture was stretched).
* **Update**: [The zero-g indicators](indicators.md): the great white's body ends inside its tail fins' root.
* **Update**: [The zero-g indicators](indicators.md), [overview](overview.md), [cabin](cabin.md) and [game tests](game-tests.md): one dropdown entry per model and one part per press; the Place Camera in IVA button; scenarios updated.
* **Update**: [The zero-g indicators](indicators.md): the great white's dorsal fin root sunk into the body (it had a gap at the front); a side preview.
* **Update**: [The zero-g indicators](indicators.md): the teddy reshaped as a chibi (small tummy, big head, tapered arms, ball feet), lighter fur with the kiwi shark stipple, a "SPACE!" tee; atlas patches sized per part; front and low previews.
* **Update**: [The zero-g indicators](indicators.md): the teddy's cartoon limbs (thin joins, ball paws and feet, a wave) and its space tee (stars, twinkles, graffiti print with outline and shadow).
* **Update**: [The zero-g indicators](indicators.md): the teddy's tee print on straight baselines, wrapped by angle.
* **Create**: [The cabin light and the IVA free camera](cabin.md): cabin light controls and the free camera from `shared/IvaCamera`.
* **Update**: [Overview](overview.md) and [game tests](game-tests.md): `CabinLights`, the window's Cabin Light and IVA Camera rows, `floaty.light`, `floaty.camera` and the `cabin` scenario.
* **Update**: [The zero-g indicators](indicators.md): a teddy bear plushie in a "Space is fun!" tee; how the print is made.
* **Update**: [The hollow pod colliders](colliders.md): window slabs fitted to the stock glass and a capsule per seated kitten (67 shapes); spawn points moved out of the kittens.
* **Create**: [The zero-g indicators](indicators.md): yarn balls, half kiwi, great white and kiwi shark plushies, their art pipeline and XML.
* **Update**: [Overview](overview.md) and [game tests](game-tests.md) for choosable indicators (`IndicatorSpawner`, the indicator picker, `floaty.spawn indicator/at/still`, the `indicators` scenario).

## 2026-12-09
* **Create**: Bundle created with the mod: [Overview](overview.md), [The hollow pod colliders](colliders.md), [Testing Floaty McFloatface in the game](game-tests.md).
