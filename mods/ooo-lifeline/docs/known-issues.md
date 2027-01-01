---
type: Known issues
description: Prototype boundaries, reproduction and next verification steps.
---
# Known issues

- The five-hull synthetic fixture forces four lines through 1,280 overlapping solids. The updated solver spends more time recovering contacts than the earlier playtest in that case. An adaptive fallback to individual casts was inconclusive. Run both comparison modes before trying a per-leaf contact cache and retain the exhaustive equivalence check.

- Fixed attachment points cannot be pushed out of another part. Deep overlaps or an enclosed gap may exhaust the four local correction passes. Check a seam with the motionless fixture in RecoveryChecks before increasing this budget. A knot embedded in another collider or a detour requiring more than ten intermediate points can show Obstructed. The bounded fallback projects the sleeve and uses the original endpoint limit. Third craft can deflect the line but receive no independent tether force. Fast movement between steps, spline smoothing and the launch arc can cross thin features. Try swept segments if the additional cost is justified.
- Round shapes use circumscribed planes. A grazing visibility ray can be blocked slightly early. Subpart poses refresh over up to eight dispatches. Very dense layouts and overlapping labels may hide a marker. Rotate the camera or switch to the paged map.
- Save and reload or rebuild a tethered craft. Runtime references are discarded when their owners disappear. Reattach manually. Stable saved part identities and a post-load rebinding test would be needed for persistent connections.
- Try very high relative speeds or time acceleration. Native spring limits can overshoot, especially if separation grows during the throw. The secondary stop reduces this. The 100 m stale-link guard releases extreme teleports. Warp remains unverified. KSA still handles lethal impacts.
- Igniting solid boosters with a drifting EVA beside the rocket can kill the kitten. In the six-engine test described in [game tests](game-tests.md), the line caught with enough force for the harness to report excessive G and hull collisions. Avoid abrupt burns with slack. A future load-limiting reel would trade extra travel for lower peak acceleration.
- The harness low profile mutes audio. Check the two stock click cues with game audio enabled. Before release, verify the interactive drag on a populated station, the editor placement on curved surfaces and reattaching after docking.
