---
type: Design
title: Window and player flow
description: The console-style window, the three buttons and when each is enabled, the hints and tooltips, what each action does step by step, the stability assist and the Thug Life toggle.
tags: [design, ux, imgui, spacecat-spiff]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T17:00:00Z }
status: stable
---

# Principles (from the owner's request)

* One console-style window (KSA `ConsoleStyle`/`ConsoleWidgets`, signature `MSC-SPF`), opened from StarMap's
  built-in **Mods** menu as a single item, **Spacecat Spiff** (no top-level menu of our own, no hotkey).
* The mode is called **Spacecat Spiff** everywhere.
* Tooltips only where a label is not self-explanatory, one short sentence each. Disabled buttons get one short
  muted hint line under them, never a tooltip.
* No node editing or tuning fields in the window: the default arrangement is fitted for the player; the vehicle
  editor is the place for custom layouts.

# Layout

**Not a Spacecat Spiff yet** (region *Suit Up*):

| Row | Content | Tooltip |
|---|---|---|
| Kitten | the target kitten's id | - |
| **Transmogrify Now!** (primary, full width) | fit parts here and fly | "Hidden tank and foot rockets, right here." |
| **Transmogrify in Editor** (full width) | fit parts, open the editor | "Same parts, then tweak them in the editor. Flies when you exit." |
| hint (muted) | why the two buttons are disabled | - |
| **Back to EVA** (danger, only when the kitten has nodes) | strip parts and nodes | - |
| **Thug Life** (full width) | the sunglasses toggle ([below](#thug-life)) | - |

**Flying** (region *Spacecat Spiff*): readouts Kitten, Fuel, TWR (min - max), Tilt; **Ignite** / **Engines off**
(one toggle) and **Back to EVA** side by side; the muted line "Up/Down arrows throttle. WASD steers, Q/E rolls.";
region *Stability Assist* with a segmented OFF / HOLD / UPRIGHT (tooltip: "When you let go of the steering keys:
nothing, stop turning, or stand back up."), then **Thug Life** (full width). Every region divider has an extra gap line above and below it. The footer shows "Working..." while a change is queued, then
the controller's status for 2.5 s.

# When the buttons work

`SpiffController.CanPromote`, first match wins (the hint text is exact; scenarios assert it):

| Condition | Hint |
|---|---|
| patches failed to install | "Spacecat Spiff could not hook into the game; see the log." |
| the vehicle editor is open | "Leave the editor first." |
| no EVA kitten is flown or in the editor | "Go on EVA with a kitten to use these." |
| the kitten is not the controlled vehicle | "Fly the kitten first." |
| on a ladder | "Let go of the ladder first." |
| a change is queued | "Working..." |

**Back to EVA** (`CanUndo`) needs a kitten with nodes or in Spacecat Spiff mode, no editor and nothing queued.

# What each action does

All run on the main thread at the next physics step (`SpiffFrameHook`).

* **Transmogrify**: add the four nodes if missing (configure), fit the default parts on free nodes
  (`SpiffFitting.Fit`: tank on Torso, rockets on both feet, rockets scaled for the body below, tank filled), enter
  Spacecat Spiff mode (snapshot the EVA flight-computer settings, stop engines, manual attitude/burn, direct
  thrust), arm the engines, apply the assist. The kitten keeps its position, velocity and vessel: it is the same
  `KittenEva`, with parts added to its own tree. A part the player already put on a node stays.
* **Transmogrify in Editor**: configure, fit, open the stock editor on the kitten (`Program.EditorFlag`). When the editor
  has closed, enter Spacecat Spiff mode and arm the engines.
* **Back to EVA**: leave the mode (restore the snapshot, stop engines), detach every part hanging from a Spacecat
  Spiff node and dispose it, remove the nodes. If a part cannot be detached the nodes stay and the status says to
  remove it in the editor.
* **Ignite / Engines off**: arm and `MainIgnite`, or `MainShutdown` and disarm. Z/X work too.

# Stability assist

Stock KSA steers a vessel two ways: in **Manual** attitude mode the steering keys command full positive or
negative torque on their axis (gimbal and RCS) with no damping; in **Auto** the flight computer holds or tracks an
attitude and turns held steering keys into rate commands (`ManualAxisOverride`, about 45 deg/s), steering the
foot rockets' gimbals. So the assist only picks the Auto target (`SpiffController.ApplyAssist`, applied at the
frame hook because the physics worker copies the flight computer back after each step):

* **Upright** (default): `TrackTarget(Up)` in the local horizon frame (`EnuBody`). Released keys stand the kitten
  back up. Measured on Earth: hover tilt under 0.5 deg and rates under 0.2 deg/s; a 0.67 s W or A tap tilts it about
  26 deg at about 50 deg/s and it is back within 3 deg and under 1.5 deg/s 3 s later.
* **Hold**: `RateHold(EnuBody)`, the same as the navball's RATE button. Released keys stop the turn and the kitten
  stays at that tilt. RATE only damps rotation, it does not remember an angle; it holds because air does not turn the
  kitten ([why](parts-and-tuning.md#why-it-flies-stably)). Measured: under 0.02 deg drift in 3 s at full throttle.
* **Off**: Manual, stock behaviour.

The choice is per session, not saved.

# Thug Life

A full-width toggle at the bottom of the window, shown whenever the flown vehicle is the target EVA kitten (plain
EVA or Spacecat Spiff, not in the editor). Off it is a default-coloured button; on (or sliding on) it is a
primary-coloured one. No tooltip. Pressing it slides the pixel sunglasses of `shared/ThugLife` in from off-screen
onto the kitten's face (rest pose 0.251, 0, -0.761 in the backpack's frame) with unscience's timing and easing,
1.2 s ease-out `1 - (1 - t)^2`; pressing again slides them back off-screen and removes them when they land.
Pressing mid-slide turns the slide round. The slides run on real time, so they play while the game is paused or
warped. The glasses stay on through Transmogrify (same kitten, in place); flying another kitten shows the button
off for it, and pressing it moves the pair over (the old one slides away). They are not saved and are dropped when the
world changes. If the renderer cannot start, the button stays off and its error shows as a muted hint.
