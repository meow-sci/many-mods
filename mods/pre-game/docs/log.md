---
type: Log
title: pre-game docs log
description: Structural changes to this bundle, newest first.
---

# Log

* 2026-12-16: launch complex editor, proving hills, saving and extensions: integration page records the VAB round the vehicle editor, Vertical / Horizontal, the proving grounds' height decal and its manifest, saving, scene actions and amendments, other mods' `ComplexScenes`, walls that hide clickable things and the new failure rows; game tests gain `complex.vab`, `complex.heights`, `complex.saved`, `complex.menu pick`, the `complex-editor`, `complex-proving` and `complex-save` scenarios and the `tests/game/mods/` fixtures; feature states E2, E3, U4, L7, A1 to A3 follow.
* 2026-12-16: `features/` added: the launch complex's feature set, one numbered row per wish of the owner, with the rule that every later wish goes there first.
* 2026-12-16: launch complex platform, launching and pointing: integration page records how the platform holds a craft and carries riders, the launch locations and the editor from a kitten, the menus and the dish; game tests gain `complex.roll`, `complex.editor`, `complex.menu`, `complex.dish` and the `complex-rollout`, `complex-launch`, `complex-dish` scenarios; credits gain the platform carrier.
* 2026-12-16: launch complex cut-out: integration page and art page give the cut-out marker (a ThinFilm mask without an alpha map) for leaves.
* 2026-12-16: launch complex site: the flattening decal follows the larger layout (centre (-150, -190), 640 m, 80.15 m, surveyed again); `complex.ground` judges the flat core by the layout and reports the art pieces separately.
* 2026-12-16: launch complex collision: integration page records statics per simulation listed as ground clutter, why postfixes on the contact callbacks stop running, why kittens on craft count as falling and the fix; game tests gain the visit, walk and physics commands and the `complex-visit` and `complex-walk` scenarios.
* 2026-12-16: launch complex: proving grounds, engine testing site, editor inside the VAB and horizontal building added to design, integration, plan and layout.
* 2026-12-16: launch complex materials: art page lists the tiling materials and their scales, the shared atlases and their cells, the bake, and the texture compression tool with what the game takes (not yet tried in the game).
* 2026-12-16: launch complex views: game tests list `complex.sun` and the `complex` shot list; integration page gains the drawing's measured costs.
* 2026-12-16: launch complex lights: integration page records how the light table becomes game lights and what was seen.
* 2026-12-16: launch complex shadows: integration page records the depth pass and its checks; `complex/credits.md` added for adapted code.
* 2026-12-16: launch complex glow and glass: integration page fixes the emissive map's alpha (always or at night) and the glass marker (a ThinFilm map) and records the stock pad image diff.
* 2026-12-16: launch complex drawing: integration page records the drawing's measured cost, its switches and the site camera; game tests list `complex.options` and `complex.camera`.
* 2026-12-16: launch complex site: integration page records the landmarks, the decal and its measured flatness, and how ground clutter is kept off the site; game tests list `complex.zones`, `complex.ground` and the `complex-site` scenario.
* 2026-12-16: launch complex system: integration page gains the surveyed site with its numbers; game tests list `complex.state`, `complex.survey` and the `complex-survey` shot list; contracts gain the launch complex records as files.
* 2026-12-15: launch complex core: integration page says what the core holds, how to run its checks and the exact meaning of every scene.json field.
* 2026-12-15: launch complex: design, integration and art pages, exit page, contract and plan added; sizes live in `complex/game/Content/layout.json`.
* 2026-12-15: rover parts in the game: parts.md gains the connectors the game needs for surfaces and nodes, sub-part names, derived wheel numbers and why cores cannot be the root; game tests list the test craft, the parts scenario and shot list, and how to test in the editor.
* 2026-12-15: game tests page added with the mod's first projects; overview says how the clock pace reaches the game.
* 2026-12-15: bundle created with the constitution, contracts, rover physics design, part contract, art guide and plan.
