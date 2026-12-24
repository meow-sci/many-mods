---
type: Design
title: The RCS puff buttons
description: How the window's Forward, Back, Up, Down, Left and Right buttons fire a Floaty vessel's RCS while held, in the seated kittens' frame, through the flight computer's manual translation path, and how they put the player's RCS and thrust mode settings back.
tags: [rcs, flight-computer, window, floaty-mcfloatface]
resource: ../src/Game/RcsPuffer.cs
generated: { by: claude-code/opus-5.5, at: 2026-12-10T18:15:00Z }
status: stable
---

# What it is for

The owner's ask (2026-12-10): buttons in the window that puff the vessel's RCS, so the player can nudge the craft
and watch the plushies drift in zero g; held, they keep firing; the flight computer's own settings must not change.

The **RCS Puff** region has six buttons, each column an opposite pair: FORWARD / BACK, UP / DOWN, LEFT / RIGHT
(`Puff.ButtonOrder`). A button fires while the mouse button is down on it (`ImGui.IsItemActive()` after the console
button, not its click); each frame held keeps the puff going for `RcsPuffer.UiHoldSeconds` (0.12 s), so a click is
a short puff. Greyed out with "This vessel has no RCS thrusters." when the target vessel has none
(`FlightComputer.VehicleConfig.HasRcs`). The pod itself has no RCS: a vessel needs RCS parts (the stock service
modules carry them).

It follows KSA's comms rule (2026.12.16.6121): a vessel flown by a probe, with no kitten able to fly it, that has lost
its signal while the Require Signal rule is on has `Vehicle.Authority` `NoSignal`, and the game refuses every command
to it, the translation keys included; the puff buttons are greyed out then with "... has no signal: commands are
refused until contact." (`RcsPuffer.CanTranslate`), and a puff stops if the signal goes while it fires. (6067 had two
such tiers, `AttitudeOnly` and `UploadedBurnsOnly`; the puff refused in both.) A crewed Floaty pod always has full control. A vessel with no control at all
(`ControlAuthority.None`: no crew able to fly and no powered probe core) still puffs, because
the harness's test vehicles spawn uncrewed; Alex confirmed on 2026-12-11 that this is intended.

# Directions

As the seated kittens see it. Their seats face the nose (+X of the pod frame) with up towards the windows (-Z), so
right is +Y (`src/Core/Puff.cs`, `PodVector`). A puff **moves the vessel** that way, as the translation keys do, so
what floats inside drifts the other way: forward sends a teddy aft. The direction is carried through the pod part's
place in the vessel (`Part.Asmb2VehicleAsmb`) into the flight computer's control frame (`FlightComputer.Ctrl2Asmb`)
and the nearest axis picks the flag: control +X `TranslateForward`, +Y `TranslateRight`, +Z `TranslateDown`
(`ThrusterController.ComputeControlMap`), negatives the opposite flags. So it stays right however the pod sits on
the vessel or whichever part is the control reference.

# How it fires

KSA's translation keys (H, N, I, K, J, L) set `ThrusterMapFlags` in `Vehicle._manualControlInputs`;
`Vehicle.PrepareWorker` copies them into `VehicleUpdateState.ManualControlInputs` for the physics step, where
`FlightComputer.ComputeRcsControl` fires the thrusters whose control map matches, if `RCSMode` is `Enabled`:
continuously in `Direct` manual thrust mode, minimum-impulse pulses every 0.15 s in `Pulse`.

`RcsPuffer`:

* A prefix on `Universe.ExecuteNextVehicleSolvers` (the same point the spawner writes state, before every
  `PrepareWorker`) decides whether to fire and picks the flag. When a puff starts it saves the flight computer's
  `RCSMode` and `ManualThrustMode`; while firing it sets `Enabled` and `Direct`; in the step the puff ends (or its
  vessel changes or goes away) it puts the saved values back.
* A postfix on `Vehicle.PrepareWorker` ORs the flag into the worker copy of the inputs for the firing vessel only.
  The player's own held keys are untouched and nothing has to be taken out afterwards.

Writing `Vehicle._manualControlInputs` instead was tried first: it fires from the harness, but `PrepareWorker` clears
the controlled vessel's held input while `ImGui.GetIO().WantCaptureKeyboard` (or the vessel is not active, or the
game runs faster than 30x), so it would not be reliable while the mouse is in the window.

# Testing

`floaty.puff` and the `puff` scenario ([game tests](game-tests.md)), on the `floaty-pod-rcs` test vehicle.
