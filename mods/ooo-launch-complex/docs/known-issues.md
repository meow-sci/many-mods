---
type: Known Issues
title: ooo-launch-complex known issues
description: Open launch complex faults, postponed work and KSA limits.
tags: [issues, ooo-launch-complex]
status: stable
---

# Open points

See [launch complex known issues](complex/known-issues.md) for the complete list. Every entry records how to reproduce the
fault, what is known and what is next. Delete a fixed entry and update the [feature row](features/launch-complex.md) in the same change.
Rover physics and its existing red checks are tracked by [OutOfOptions](../../ooo-rovers-core/docs/known-issues.md).

# Limits of the game (build 2026.12.16.6121)

* The game can stop when the editor opens on a craft just spawned ("Collection was modified" in `SequencePerformanceList.Compute`).
  Seen in test runs only; start the run again. See the [complex list](complex/known-issues.md).
* KSA does not start with a system in which no body has an ocean, so the launch complex without Earth cannot be tested there.
* In the final review, a four-part crewed Mk1 capsule, LF tank and LR91 rocket launched intact at full throttle on both
  ordinary CCSFS LC-39A and the complex’s LC-1 (native landmark key `Meow Space Center LC-1`). After saving and reloading the parked rocket, full throttle broke it up in the first
  physics frame on both pads, even without editing or moving the platform. A separate Core + test bridge instance with
  neither Pre Game nor OutOfOptions reproduced the same breakup on CCSFS LC-39A. The matched loaded stock rocket launched
  intact at 30% throttle. Changing the custom deck clearance and disabling the complex colliders did not resolve the
  full-throttle failure. The native game behavior needs investigation independently of the launch complex.
