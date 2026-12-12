---
type: Part Guide
title: Beverage Cooler
description: The Beverage Cooler part for players and maintainers - where to find it, its two finishes, what it stores, how KSA saves it, what its art costs, and the move from unscience.
tags: [wing-walker, parts, beverage-cooler, life-support]
resource: ../assets/BeverageCooler.xml
status: stable
---

# Beverage Cooler

An asset-only part shipped by Wing Walker. Find **Beverage Cooler** in the editor's **Wing Walker** category.
It shipped with unscience until 2026-12-11 (under Unscience Supplies, Life Support and Structural); the part IDs
kept their `Unscience_Cooler_*` names, so craft and saves made then load unchanged with Wing Walker installed. The native variant control chooses **Red**
(`Unscience_Cooler_Red`) or **Stainless Steel** (`Unscience_Cooler_StainlessSteel`). Both use the
same mass, mounting, supplies and animation; KSA displays the native variant IDs in its selector.
Use the part's native **Actuate** slider to open the lid. It turns 100° around the rear hinge over
1.2 seconds, with a matching moving collider. The cooler surface-mounts from its flat base.

The roughly 65 × 40 × 46 cm cooler weighs 5.5 kg empty. Its 30 L native supplies locker holds
**12 meals and 2 CO₂ scrubber canisters**, adding 7.8 kg when full. Since KSA 6067 packs meals
denser, the locker's `Habitat` declares `MaxMeals="12"` to keep that capacity. KSA controls loading,
consumption and transfers. Crew access follows native habitat passage rules: both ends and any
intervening parts must support the passage. An arbitrary surface attachment does not guarantee
access from a cabin. This is native food/scrubber storage; beverage-specific consumption, cooling,
water and oxygen tanks, crew seating and pressurization are not provided.

Native transfers within a shared habitat zone require an able crew carrier. With life support
enabled, a healthy EVA kitten with suitable cargo space can retrieve supplies within 2 metres of
the locker, even when the locker is outside the cabin's habitat zone.

KSA saves the selected variant, remaining supplies and fractional consumption, lid position and
target, and part placement in its normal scene saves. Blueprints follow KSA's native resource policy.
No sidecar record or runtime feature code is needed. Keep the part IDs, module keys and ordered `Body`, `Lid`, `LidCollider`
placements stable for existing craft. Removing the assets makes their craft dependency unavailable.
Native save/load and blueprint acceptance are listed in [the acceptance plan](plans/BEVERAGE_COOLER.md).

The exterior and trim use custom GLB meshes and three diffuse/normal/ORM material sets. The inner
tub and lid underside have separate meshes referencing native `CoreSurfacesB_Material` gold foil;
no Core texture payload is copied. Correct winding makes those surfaces visible from inside/below.
Editable Blender
source, previews and rebuild instructions live in [Art](../assets/Art/BeverageCooler.md). Only XML, runtime meshes,
animation and PNG textures ship. Both visual variants share the same collider-only lid subpart;
their differing body/lid shells contain only rendering and picking modules, as KSA's cosmetic
variant validator requires, and the trim and lining are subparts both finishes share. [Integration details](scope/beverage-cooler.md).
There are six visible meshes and two picking proxies. All twelve render-model keys (eight drawn on a
craft, four for the editor's icon only) are globally unique. Durable gameplay keys and the first three save slots never
change; new render slots go after them.

Runtime art now has **710 visible triangles** instead of 9,260, with simplified hardware and nine
**128px** texture maps. Coarse open-tub/lid picking proxies use **112 triangles** instead of another
9,260; they retain the exterior bounds but omit exact small hardware and smooth bevel geometry.
Physical colliders, mass, supplies, variants and lid motion are unchanged. The exported workload
reduction is verified; an in-game frame-time comparison is still needed to establish its effect
on the reported FPS problem.

The [native checks](../tests/WingWalker.NativeTests/README.md) cover inheritance, the native variant validator,
supplies capacity, the render-model cache and module-data serialization. The `cooler` scenario
([game-tests.md](game-tests.md)) covers it in the game: a fresh cooler's full load, the lid opening and closing, and
a half-open lid and the stores surviving a save and load.

Run `python3 mods/wing-walker/tools/check-cooler-assets.py` from the repository root to check exported geometry,
proxy bounds, texture budgets and one-sided surface coverage; add `--json` for measured counts and
ray hits. The checker also verifies the closed lid shell/foil seam. `tools/check-stage.py` runs the same check on
the release package.

The editor's part icon shows the whole cooler from a three-quarter angle with the lid open and the gold lining in view, in
the finish selected. The part itself starts shut. How: [overview](overview.md), "Editor category and part icons".
