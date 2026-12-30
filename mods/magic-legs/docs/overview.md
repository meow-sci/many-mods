---
type: Mod Overview
title: Magic Legs overview
description: Packaging, controls and the split between stock deployment, crash limits and the suspension solver.
---

# Magic Legs

The asset row patches only `CrashTolerance` on `CoreLandingA_Prefab_MediumLandingLegA`. It supplies 65 MPa at load time even if a future build authors its own value. In build 6121 stock derives 13.65 MPa. Check for new physics before enabling this solver alongside a future native suspension.

StarMap loads `MeowSci.MagicLegs`. The entry point installs Harmony patches and uses shared ModsMenu to add **Mods > Magic Legs > Settings** and **Suspension HUD**. An immutable settings record is published after the vehicle workers join. The crash slider sets the stock template in pascals. Session tuning stays in memory. [Vehicle marks](marks.md) have a separate save file. Removing the mod leaves ordinary stock vehicles.

The [flight controls](../README.md#level-your-vessel) use four weakly keyed master limits per vessel and independent limits per part. On each joined frame resolve the leg against its current owner and publish the four effective factors by value. A weak list tracks deployments for the joined update. Retracted or collected legs leave the list on that update. The worker reads the same global force law for every leg. The list displays effective values as a 2×2 grid of capsules. A gold fill and outline indicate an explicit limit, including a zero setting. Drag a meter inline to set its limit. Row resets restore vessel defaults or clear one leg’s overrides. Leg selection only highlights the matching foot. The HUD draws in flight using ImGui and its own copies of the Conductor layout helpers. Only position and size go to `magic-legs/hud-layout.json` under KSA documents.

* [Suspension](suspension.md) covers design, sources, calibration and the physical boundaries.
* [Earlier drop tests](tuning.md) explain the XML default.
* [Verification](game-tests.md) covers build, harness and release checks.
* [Known issues](known-issues.md) lists remaining limits and checks.
