---
type: Design
title: The cabin view window
description: How the window's Cabin View switch leases one of KSA's spare camera viewports and shows it in the mod's own console-style window looking round a Floaty cabin from ten vantage points (the < > 1..10 buttons under the picture), drag-to-look, how the pose is written each frame, and why the picture is brighter than the main view.
tags: [camera, viewport, window, iva, floaty-mcfloatface]
resource: ../src/Game/CabinViewport.cs
generated: { by: claude-code/opus-5.5, at: 2026-12-10T20:20:00Z }
status: stable
---

# What it is for

The owner's ask (2026-12-10): instead of going into IVA, a button in the window opens a view inside the cabin to
watch the plushies float, with ten numbered vantage points in one row and < and > buttons that cycle through them;
the button is a toggle that shows and hides the view.

Then (same day): skin the window in the console theme, move the `<` `1`..`10` `>` buttons into it under the picture
(the Floaty window keeps only the switch), and let a click-and-drag on the picture turn the view from the same spot
(not a free camera), picking a view snapping back.

The Floaty window's **Show Cabin Viewport Window** switch (in the Cabin View region) opens or closes the **Cabin View** window (`src/Ui/CabinViewWindow.cs`,
console style, `MSC-FLT` tag) beside it: the picture, then `<`, `>` and `1` to `10` in one row under it (the current
one highlighted, each number's tooltip names it; `<` and `>` wrap), then a muted help line, "Click and drag in viewport
to move camera"; the footer names the current vantage point and
says "(turned)" after a drag. Its close box is the switch too. The main view stays where it is.

**Drag to look.** Holding the left button on the picture and moving turns the view the way the pointer moves
(mouse-look, as KSA's IVA camera), a picture height per field of view: yaw about the vantage point's up, pitch
about its right, pitch held within 85 degrees. The camera does not move. Picking any vantage point, the current one
included, sets both back to 0.

# The vantage points

`src/Core/CabinViews.cs` (game-free), each `At`, `Look` and `Up` in the pod frame (+X nose, -Z windows, +Z floor):

| # | Name | From | Looking at |
| --- | --- | --- | --- |
| 1 | Window A | beside window A (+Y) | the seat B kitten |
| 2 | Window B | beside window B (-Y) | the seat A kitten |
| 3 | Instrument panel | in front of the panel | both kittens' faces |
| 4 | Under the panel | low, by the panel | up and aft at the kittens and the hatch |
| 5 | Between the kittens | between their heads | forward at the panel and both windows |
| 6 | Over the shoulders | high behind their heads | forward and down, the planet through the windows |
| 7 | Hatch | the window-side ceiling | down at the cabin, nose up |
| 8 | Between the laps | the floor between the seats | up at the hatch, nose up |
| 9 | Low corner A | low by window A's wall | across at the seat A kitten |
| 10 | High corner B | high by window B's wall | across at the seat B kitten |

The kittens' heads are big and fill much of the cabin behind them, so points near them see fur at the edge. They
were picked from in-game shots of twenty-two candidates; the harness's `floaty.view.cabin` `at`/`look`/`up` tries a
new one without a rebuild. Field of view 80 degrees; the picture opens at 720 x 450 and follows the window's size.

# How it works

`CabinViewport`, modelled on unscience's Hot Pursuit (`mods/unscience/hot-pursuit.lib`):

* **One of KSA's camera viewports.** KSA builds four spare secondary viewports at startup (the windows **View > Add
  Camera** opens). `ViewportRegistry.TryClaimSecondaryViewport` leases one for an owner token. It is named, set to
  Fixed camera mode, sized, follows the pod's vessel (floating origin) and marked `SetInsideVehicle(true)`, so
  `ViewportEx.RendersInterior` is true and every cabin's `Internal` models are drawn in it (Floaty's own cabins are
  drawn anyway). If all four are in use the Floaty window says so.
* **The mod's own window.** KSA would draw a plain ImGui window for it (`GameViewport.DrawImGui`: title, close box,
  `ImGui.ImageWithBg(ImGuiTexture)`, an input blocker, its menu bar on hover). A prefix on `DrawImGui` returns false
  for the leased viewport only, and `CabinViewWindow` draws `viewport.ImGuiTexture` with `ImGui.Image` inside
  `ConsoleStyle.BeginWindow` instead, sets the viewport's `Position` and `ImGuiId` as KSA would, and lays an
  `InvisibleButton` over the picture for the drag. The viewport is rebuilt at the picture's size once that has held
  for 10 frames, as KSA does (`RequestResize`, which needs `SetResizeAllowed(true)`; it does nothing otherwise and
  the picture is stretched). The body is `ConsoleStyle.BeginBody` with explicit bounds and `NoScrollbar`: the picture
  leaves room for the button row as measured last frame (the widget style's spacing differs from the window's, so a
  computed height left a permanent scrollbar). The viewport's own `Hovered` flag is never set, so KSA's camera input never reaches it.
* **The pose, in phase with the frame.** A prefix on `FixedController.OnFrame(IViewport, double)` returns false for
  this viewport only and writes the pose itself: the pod part's `MatrixAsmb2Ego` (from the vessel's, against the main
  camera, as the render uses) carries `At` and `Look` to ego space; `Camera.EgoToEcl` gives `PositionEcl`;
  `Camera.LookAtRotation(forward, up)` the rotation. `GameViewport.OnFrame` bakes the matrices right after. The nearby
  body is mirrored onto the camera as KSA does only for the main one (lighting and atmosphere read it).
* **Drag to look.** `Pose` turns the vantage point's forward by `Yaw` towards its right (`forward x up`, the
  camera's +X in `Camera.LookAtRotation`) and then by `Pitch` towards its up, and rebuilds up from the new right.
* **Placing the window.** It opens left of the Floaty window, top edges level (`SpawnerWindow.LastPos`); after that
  the player can drag and resize it.
* **Closing.** The switch and the window's close box release the lease. `Update` (every frame) also lets go when the
  lease is gone or the vessel goes away. Release clears the inside-vehicle flag and the nearby body, which a stale
  lease would otherwise pass to the next owner.

# Why it is brighter than the main view

KSA renders a secondary viewport with `Program.RenderViewport`, which draws the scene but none of the main view's
light passes (`LightSystem.RenderShadowPass` and its compute passes, the cascaded sun shadows, cloud shadows, the
terrain sun shadow): inside the cabin, the hull casts no shadow, so the sun lights everything it faces. The tone
mapping is the same as the main view's (`_compositeRenderer` per viewport, same exposure). KSA's camera windows are
still being worked on by its developers; a mod cannot add those passes without re-running the main view's frame for
it, so this is left as it is. Re-checked on KSA 2026.12.16.6121: the main view shades most meshes deferred
(g-buffer, ambient occlusion, a shadow pre-pass, and since 6121 screen space shadows) but `RenderViewport` still draws secondary viewports forward
without any of it, and the game's own camera windows now fit within the main view (`GameViewport.FitToMain`); this
window never exceeds it because `ConsoleStyle.BeginWindow` pins it inside the main viewport.

# Testing

`floaty.view.cabin` and the `cabin-view` scenario ([game tests](game-tests.md)).
