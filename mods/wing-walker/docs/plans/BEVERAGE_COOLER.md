---
type: Validation Guide
title: "Beverage Cooler acceptance plan"
description: "What native checks and the cooler scenario cover for the Beverage Cooler, and the hands-on checks still open; recorded while the part was in unscience."
tags: [wing-walker, beverage-cooler, validation, acceptance, saves]
---

# Beverage Cooler acceptance

Covered in the game by the `cooler` scenario since 2026-12-11 ([game-tests](../game-tests.md)): both finishes load 12
meals and 2 canisters fresh, the lid opens fully, half and shut, and a half-open lid and full stores come back from a
save and load. The pictures show the lid and body in matching finishes and a solid foil lining. Unequal, depleted
stores, crew access, EVA transfers, blueprints and the editor are still by hand.

All durable state is native: selected part variant/placement, Habitat meals/canisters and
fractional consumption, and KeyframeAnimation current/target times. No sidecar ID/version or
participant is added. Native prepass/deserializer/family validation (last run against 6067, with the new
`MaxMeals="12"` cap) and PartInstance XML round trips cover both variants with different depleted stocks and partially opening/closing lids.
They do not replace a running-game acceptance pass. [Contracts](../scope/beverage-cooler.md).

The initial in-game report confirms actuation plays, but exposed a body mesh used as the lid and
both finishes red. Native PartModel cache aliasing caused both defects. The fix uses unique render
keys without changing saved part/module identities; restart KSA before retesting the update.

The low-poly update retains XML mechanics, the earlier six mesh IDs/eight render keys and durable
save/module identities. Runtime art has 710 visible/112 picking triangles and nine 128px maps.
Coarse open-tub/lid proxies omit exact microhardware/bevel geometry while preserving outer bounds.
`tools/check-cooler-assets.py` enforces export budgets and bounds, also through package validation.
This measured workload reduction does not establish the cause of the reported FPS issue; native
frame-time profiling remains pending.

The underside correction adds two foil meshes/four stateless model keys, for eight meshes/twelve
render keys overall. All older IDs, Body/Lid/LidCollider slots and native gameplay/save keys remain.
The native Core material is referenced without copied textures. Front-facing ray coverage and a
closed visual lid seam are export-checked; native colliders/pressure behavior are unchanged.
Focused temporary fixtures reject flipped cap winding even with matching flipped normals, a
removed annular rim triangle and an incorrect native foil material binding. The twelve-model
native cache fixture preserves exact template/mesh/material identity and restores its test caches.

- [ ] Restart and load an older cooler scene. Look into the tub and below the open lid/bottom in
  both finishes: foil surfaces must be solid with no sky through the center or edge annulus. Check
  partial/closed lids, lighting/shadows and retained supplies/current/target after repeated A→B→A.

- [ ] Restart KSA and compare the same scene/camera, resolution, lighting and mod stack before/after
  the art change, with no cooler, one cooler and many coolers. Record CPU/GPU frame times and
  renderer memory where available; distinguish a measured improvement from an unproven cause.
- [ ] Load an existing craft with depleted supplies and a partial lid. Confirm stable native
  stock/state, animation and physical contacts. Select body/lid/cavity in both finishes; picking
  follows coarse proxies rather than every hardware/bevel detail. Check thumbnails, shadows and
  native bounds/culling at several distances and lid positions.

- [ ] Load a craft saved with the first cooler build. Confirm one body plus an actual thin lid,
  matching lid/body finish in both variants, retained supply depletion and partial lid state. Repeat
  variant switching after other coolers have rendered to exercise the populated global model cache.
- [ ] In the editor find Beverage Cooler in the Wing Walker category. Cycle Red/Stainless
  Steel before placement, while grabbed and on a placed part; mass/supplies/connectors remain equal,
  appearance changes, and no VariantDrift or missing asset warning occurs. Copy/symmetry/undo/redo
  preserve native state without duplicated resources.
- [ ] Open/close and stop the native Actuate slider midway. Inspect lid picking/contact debug
  geometry: shell and shared collider rotate together about the rear hinge, the front rises, the
  body/cavity stay fixed, and open/closed/midway thumbnails and shadows remain sensible.
- [ ] Verify full storage is 12 meals+2 CO₂ scrubbers; consume or transfer different amounts from
  two coolers and observe native mass changes. Check a compatible habitat passage and a blocked
  surface attachment independently; blocked cabins must not gain access. No water/oxygen tank or
  occupied crew habitat is expected from this supplies-only part.
- [ ] With life support enabled, use a healthy EVA kitten with cargo space to retrieve/return
  supplies inside 2 m; repeat outside range and without cargo space. In-zone transfers require an
  able crew carrier. Verify native availability checks and remaining supplies/mass.
- [ ] Save A with both variants, unequal depleted stock and one partly opening/one partly closing
  lid. Reload twice, A→B→A, restart and reload: exact variants, placement, supplies/debts, current
  lid pose and continuation restore without refill, duplication or compounding transforms.
- [ ] Save/reopen blueprints with both variants and partial lids; record native blueprint resource
  policy. Load a vanilla save/new system and return to A; no previous scene state remains. Test a
  throwaway save with cooler assets missing, then reinstall and load the untouched original.
