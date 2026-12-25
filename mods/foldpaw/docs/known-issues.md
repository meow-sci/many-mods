---
type: Reference
title: Foldpaw visual and traversal limits
description: Where the rendering approximation and terrain placement can become visible.
---

# Limits

- The rear view shows an open cut through the suit and interior meshes. The original shadow remains whole. Interplanetary jumps switch characters at handoff. A remote object between the virtual camera and aperture may appear in the feed. Secondary views do not recurse. If the shader layout changes, check the clipping diagnostic before relying on the cut.
- Open enough other camera windows to exhaust spare viewports. A missing feed leaves an empty ring. A failed native pass can use a simpler animated HUD trapezoid. The overlay lacks depth and partial rendering. Close extra windows to restore feeds.
- Aim at a transparent effect or a custom draw that skips both KSA depth passes. It cannot be picked and the surface behind it may receive the shot. Check the two resolved depth outputs after a game update. A very thin edge can have an ambiguous normal. At long distances precision depends on how many pixels cover a mesh. A rapid shot without a matching preview can shift slightly when the rendered depth sample arrives. For scenery with no terrain or vehicle hit behind it, the first visible frame needs that depth sample.
- A moving gate follows its host assembly. Independently animated parts or docking changes that replace the vehicle ID can misalign or suspend a gate. An unmatched depth hit uses the planet frame. For an upright wall the transfer plane sits 50 cm ahead of the image to clear the suit. The equivalent floor offset is 70 cm. No hole is cut in colliders. Dragging through the support or enlarging a gate across uneven ground may bury part of the image. Pivot back or move to a flatter surface. Protrusions, moving obstructions, ground at the sill or an oversized collider can still block a crossing. A wall exit uses a camera near the opening, reducing parallax. Orbit the chase camera away from solid scenery if it blocks your view after arrival.
- KSA provides four spare camera slots on this build. More gates still draw rims and transport kittens. Each visible channel gets priority for one feed. Unloaded areas may lack nearby scenery and active physics.
- A rover wider than the gate transfers as a whole. The frame will overlap the chassis and wheels as the center approaches. Use clear terrain for large vehicles. An obstacle may prevent the center from reaching a wall gate. On-rails travellers are excluded. Only the MoonBuggy has been tested for vehicle traversal.
- Use unscaled EVA kittens in active physics bubbles. Ladder and swimming states are excluded. Other hand-pose mods can contend for the same bones. Ownership uses KSA roster IDs. Keep the save’s sidecar when copying a save. Channels 0–3 are active. Older pairs beyond those four remain in the sidecar and cannot be selected. Kittens previously using retired channels start on channel 0.
