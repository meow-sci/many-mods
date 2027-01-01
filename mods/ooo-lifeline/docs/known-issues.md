---
type: Known issues
description: Prototype boundaries, reproduction and next verification steps.
---
# Known issues

- Fly behind a hull with slack. The visual sleeve can penetrate the hull. Constraints connect endpoints only. Check a bounded collision proxy against complex ships before adding wrap behaviour.
- Save and reload or rebuild a tethered craft. Runtime references are discarded when their owners disappear. Reattach manually. Stable saved part identities and a post-load rebinding test would be needed for persistent connections.
- Try very high relative speeds or time acceleration. Native spring limits can overshoot, especially if separation grows during the throw. The secondary stop reduces this. The 100 m stale-link guard releases extreme teleports. Warp remains unverified. KSA still handles lethal impacts.
- Igniting solid boosters with a drifting EVA beside the rocket can kill the kitten. In the six-engine test described in [game tests](game-tests.md), the line caught with enough force for the harness to report excessive G and hull collisions. Avoid abrupt burns with slack. A future load-limiting reel would trade extra travel for lower peak acceleration.
- The harness low profile mutes audio. Check the two stock click cues with game audio enabled. Before release, verify the interactive drag on a populated station, the editor placement on curved surfaces and the optional second line after docking.
