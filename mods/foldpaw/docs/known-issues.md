---
type: Reference
title: Limits of the first Foldpaw build
description: Where the rendering approximation and terrain placement can become visible.
---

# Limits

- Orbit a camera nearly parallel to a gate during a crossing. The second pose uses depth testing against the rectangle. A limb can protrude past its edge, a remote object between the mapped eye and aperture can appear, and the extra pose omits separate fur shells and shadows. For exact cuts, investigate per-mesh clip planes and clipping the remote camera at the exit. Secondary views do not recurse.
- Open enough other camera windows to exhaust spare viewports. A missing feed uses a HUD marker, and a failed native pass can use a HUD image. The overlay lacks depth and partial rendering. Close extra windows to restore feeds.
- On uneven ground the lower rim may intersect the terrain. The sill offset reduces this on flat sites. Shots through scenery sample the terrain underneath. There is no collider cut or exit obstruction test. A future surface picker should test the full exit envelope.
- Use an unscaled EVA kitten in a surface physics bubble. Ladder and swimming states are excluded. Other hand-pose mods can contend for the same bones. Changing control clears the pair.
