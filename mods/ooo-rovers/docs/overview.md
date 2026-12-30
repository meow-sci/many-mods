---
type: Mod Overview
description: Asset-only package of official rover parts and native prebuilt vehicles.
---
# Out of Alignment Rovers

This package supplies the official content for the part-independent rover core. The manifest loads the rover parts, rally lamps, reusable cart running gear and prebuilt declarations. The core's registered XML components and asset type supply their behavior; the pack has no assembly. The core reads `OutOfOptionsPrebuilts.xml` at startup to register all nine vehicles with KSA's **File > Launch Existing Vehicle** menu. See [the designs and steering defaults](rovers/parts.md#ready-made-rovers).

To build a release, run `dotnet build mods/ooo-rovers/OutOfAlignmentRovers.slnx -c Release` from the repository root. Run the part and stage checks and use the core's [game tests](../../ooo-rovers-core/docs/game-tests.md) with both packages enabled.
