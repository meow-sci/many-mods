---
type: Reference
title: Foldpaw visual and traversal limits
description: Where the rendering approximation and terrain placement can become visible.
---

# Limits

- Orbit a camera nearly parallel to a gate during a crossing. The second pose uses depth testing against the oval image. The crossing test still uses the full rectangular envelope, so a grazing corner crossing can start in the mist. A limb can protrude past its edge, a remote object between the mapped eye and aperture can appear, and the extra pose omits separate fur shells and shadows. For exact cuts, investigate per-mesh clip planes and clipping the remote camera at the exit. Secondary views do not recurse.
- Open enough other camera windows to exhaust spare viewports. A missing feed leaves an empty ring. A failed native pass can use a simpler animated HUD oval. The overlay lacks depth and partial rendering. Close extra windows to restore feeds.
- Aim at a transparent effect or a custom draw that skips both KSA depth passes. It cannot be picked and the surface behind it may receive the shot. Check the two resolved depth outputs after a game update. A very thin edge can have an ambiguous normal. At long distances precision depends on how many pixels cover a mesh. A low flat deck within 20 cm of the height map can be treated as ground.
- Gates preserve their planet-fixed position. Shoot a moving hull to see the hull move away. Following it would require a persistent target ID and local transform. For an upright wall the transfer plane sits 50 cm ahead of the image to clear the suit. No hole is cut in colliders. Protrusions, moving obstructions, ground at the sill or an oversized collider can still block a crossing. A wall exit uses a camera near the opening, reducing parallax. Orbit the chase camera away from solid scenery if it blocks your view after arrival.
- KSA provides four spare camera slots on this build. More gates still draw rims and transport kittens. The most prominent feeds take priority. Unloaded areas may lack nearby scenery and active physics.
- A rover wider than the gate transfers as a whole. The frame will overlap the chassis and wheels as the center approaches. Use clear terrain for large vehicles. An obstacle may prevent the center from reaching a wall gate. On-rails craft and inertial physics bubbles are excluded. Only the MoonBuggy has been tested for vehicle traversal.
- Use unscaled EVA kittens in surface physics bubbles. Ladder and swimming states are excluded. Other hand-pose mods can contend for the same bones. Ownership uses KSA roster IDs. Keep the save’s sidecar when copying a save.
