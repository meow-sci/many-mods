---
type: Mod Overview
title: Magic Legs overview
description: Packaging, controls and the split between stock deployment, crash limits and the suspension solver.
---

# Magic Legs

The asset row patches only `CrashTolerance` on `CoreLandingA_Prefab_MediumLandingLegA`. It supplies 65 MPa at load time even if a future build authors its own value. In build 6121 stock derives 13.65 MPa. Check for new physics before enabling this solver alongside a future native suspension.

StarMap loads `MeowSci.MagicLegs`. The entry point installs Harmony patches and adds **Mods > Magic Legs**. An immutable settings record is published after the vehicle workers join. The crash slider sets the stock template in pascals. Session settings do not add save data. Removing the mod leaves ordinary stock vehicles.

* [Suspension](suspension.md) covers design, sources, calibration and the physical boundaries.
* [Earlier drop tests](tuning.md) explain the XML default.
* [Verification](game-tests.md) covers build, harness and release checks.
* [Known issues](known-issues.md) lists remaining limits and checks.
