---
type: Design
title: The cabin view window
description: How the window's Cabin View switch opens one of KSA's spare camera windows looking round a Floaty cabin from ten vantage points (the < 1..10 > buttons), without leaving the main view, and how the pose is written each frame.
tags: [camera, viewport, window, iva, floaty-mcfloatface]
resource: ../src/Game/CabinViewport.cs
generated: { by: claude-code/opus-5.5, at: 2026-12-10T18:30:00Z }
status: stable
---

# What it is for

The owner's ask (2026-12-10): instead of going into IVA, a button in the window opens a view inside the cabin to
watch the plushies float, with ten numbered vantage points in one row and < and > buttons that cycle through them;
the button is a toggle that shows and hides the view.

The **Cabin View** region: the **Cabin View** switch opens or closes a camera window ("Floaty Cabin View") looking
into the chosen vessel's Floaty cabin; below it `<`, `1` to `10` and `>` in one row (the current one highlighted,
each number's tooltip names it); **Vantage** shows the current one's number and name. `<` and `>` wrap. The main
view stays where it is.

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
new one without a rebuild. Field of view 80 degrees; the picture 720 x 450.

# How it works

`CabinViewport`, modelled on unscience's Hot Pursuit (`mods/unscience/hot-pursuit.lib`):

* **A camera window of KSA's own.** KSA builds four spare secondary viewports at startup (the windows **View > Add
  Camera** opens). `ViewportRegistry.TryClaimSecondaryViewport` leases one for an owner token; KSA draws its window
  (title, close box, the picture) in `GameViewport.DrawImGui`. It is named, set to Fixed camera mode, sized,
  follows the pod's vessel (floating origin) and marked `SetInsideVehicle(true)`, so `ViewportEx.RendersInterior` is
  true and every cabin's `Internal` models are drawn in it (Floaty's own cabins are drawn anyway). If all four are in
  use the window says so.
* **The pose, in phase with the frame.** A prefix on `FixedController.OnFrame(IViewport, double)` returns false for
  this viewport only and writes the pose itself: the pod part's `MatrixAsmb2Ego` (from the vessel's, against the main
  camera, as the render uses) carries `At` and `Look` to ego space; `Camera.EgoToEcl` gives `PositionEcl`;
  `Camera.LookAtRotation(forward, up)` the rotation. `GameViewport.OnFrame` bakes the matrices right after. The nearby
  body is mirrored onto the camera as KSA does only for the main one (lighting and atmosphere read it).
* **Placing the window.** KSA opens it at the top right, over the Floaty window: for its first three frames the
  Floaty window moves it to its left (`ImGui.SetWindowPos` by name). After that the player can drag it.
* **Closing.** The switch releases the lease. KSA's close box releases it too (`GameViewport.DrawImGui`); `Update`
  (every frame) sees the lease gone and the switch turns off. It also lets go when the vessel goes away. Release
  clears the inside-vehicle flag and the nearby body, which a stale lease would otherwise pass to the next owner.

# Testing

`floaty.view.cabin` and the `cabin-view` scenario ([game tests](game-tests.md)).
