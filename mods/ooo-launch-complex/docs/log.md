---
type: Log
title: ooo-launch-complex docs log
description: Structural changes to this bundle, newest first.
---

# Log

* 2026-12-21 — Fixed a render-hook load-order incompatibility with purr2d2 and added the [early-render-patch regression](game-tests.md#render-hook-compatibility). The site now submits through the native frame caller before static instance upload.

* 2026-12-21 — Selected a connected native plume trail with the firing motor's template and stock lifetime/expansion behavior after the [flame trench visual and performance trials](plans/flame-trench-smoke.md#connected-trail-validation).

* 2026-12-20 — Documented the [flame trench smoke plan](plans/flame-trench-smoke.md), including the actual deflector geometry, KSA's native plume behavior and performance targets.

* 2026-12-20 — Set the default editor launch site to Jazzy Rover Proving Grounds for rovers and VAB (Simon’s Shed) for rockets. Added drag-to-look camera views and sorted the available camera and kitten destinations.

* 2026-12-20 — Partitioned the complex's road network and collision surfaces, including the facility gates, ramp transition, aprons and parking. A subsequent full collider audit moved a flood mast off the proving-ground lane, clipped the end of the engine approach and pad apron, partitioned the dome plinths and Mission Control tiers, and removed fully contained same-group boxes at export. VAB route paint now uses an opaque material sharing the original atlas.

* 2026-12-20 — Made One Way Works Spaceport the official mod display name and consolidated the Mods menu into its map toggle. The map header, settings popup, and alphabetical spawn and camera choices now use the common HUD controls. Debris is excluded from map counts and markers.

* 2026-12-20 — Made the kitten HUD draggable, scalable and independently toggleable. Corrected the reversed signs, dome footings, entrance landing and engine road surfaces, rotated plaza furnishings and seal, removed stray atrium rocks and column planters, bollards, the perimeter foliage belt, and the suspended Mission Control screen banks. Moved the Plaza visit point behind the parked carts.

* 2026-12-20 — Adopted the approved One Way Works Spaceport identity across the facility artwork, signage, vehicle liveries, console signatures and mod UI launch-location label. The native landmark keys, memorials and provisional Pre Game mod name are preserved. The owner approved 57 native KSA captures of the rebrand. See [facility signs](complex/design.md#facility-signs), [art](complex/art.md#materials) and [game tests](game-tests.md).

* 2026-12-19 - Adopted the `ooo-launch-complex` package identity and moved its cart design declarations to the native prebuilt asset contract. The official rover asset pack and part-free core are now required; added a clean four-package integration harness configuration.

* 2026-12-19 - Updated the complex cart bodies and designs to consume OutOfOptions-owned cart running gear.
* 2026-12-19 - Updated the cart and horizontal build editor tags to the Rovers category shared by OutOfOptions.

* 2026-12-19 — Updated the cart components, editor category and static science exhibits to the OutOfOptions XML and asset namespace.

* 2026-12-18 — Extracted the rover provider into [OutOfOptions](../../ooo-rovers-core/docs/index.md); ooo-launch-complex owns the site and carts and imports the provider contract. The earlier entries record the original combined package.

* 2026-12-18 — Corrected the moving crawler render pose so the visible deck follows the rocket in every viewport at
  high time compression. [Integration](complex/integration.md#platform) records the transform and
  [game tests](game-tests.md#verification-history) the 100x and 1000x measurements.

* 2026-12-18 — Completed the [player interface review](game-tests.md#player-interface-review-2026-12-18): site map and EVA teleport, integrated Quick Vessel Switch, contextual kitten controls, build and launch handoff, persistent layout and guide, rover status/SETTINGS, shared camera placement, and confirmed cart return and dish status. Added live scenarios and the shared camera/layout contracts.

* 2026-12-17 — Added the [Sticky/Car mode toggle](../../ooo-rovers-core/docs/rovers/integration.md#sticky-and-car) beside the driving HUD's set-speed readout.

* 2026-12-17 — Repositioned the [PSSPS dome lettering](complex/art.md#materials) left along the Mission Control sphere with curved glyphs, rails and rib attachments, with matched day, sunset and night views.

* 2026-12-17 — Applied the three approved Daishi inspection-mark variants to eight rover parts with [physical-size UV projection](../../ooo-rovers/docs/rovers/art.md#daishi-inspection-marks).

* 2026-12-17 — Added catman equipment maker's plates and the [complex-catman review shots](game-tests.md), using a shared opaque 256 px map and moving crawler geometry.

* 2026-12-17 — Renamed the native launch landmark to Jazzy Rover Proving Grounds and migrated the former new-game start selection in [integration](complex/integration.md#where-it-stands).

* 2026-12-17 — Revised the [Jazzy Proving Grounds gateway](complex/design.md#facility-signs) with wrinkled gold foil lettering, ivory steel accents and a navy panel.

* 2026-12-17 — Refined [Simon’s Shed](complex/design.md#facility-signs) with ivory faces, individual navy silhouette backings and concealed night lighting.

* 2026-12-17 — Revised the [memorial signs](complex/design.md#facility-signs) with red channel lettering for Simon’s Shed and moved PSSPS onto the dome shoulder.

* 2026-12-17 — Added the [memorial signs](complex/design.md#facility-signs) and [matched game views](game-tests.md) for Simon’s Shed, Jazzy Proving Grounds and the PSSPS dome letters.

* 2026-12-17 — Recorded [wheel and HUD performance measurements](game-tests.md#wheel-and-hud-performance-review) and the [bit-for-bit solver comparison](../../ooo-rovers-core/docs/rovers/physics.md#solver-performance-check).

* 2026-12-17 — Added an [in-game regression scenario](game-tests.md#scenarios) for lift-off from the crawler before LC-1, both rolling and stopped.

* 2026-12-17 — Added [stair and bench texture alignment checks](game-tests.md#stair-and-bench-texture-alignment) for local-grain and grating UVs.

* 2026-12-17 — The [launch complex HUD](complex/design.md#playing-from-the-launch-complex-hud) starts with its launcher visible and has a shortcut to the shared Parkes controls.

* 2026-12-17 — Added the [launch complex HUD and cameras](complex/design.md#playing-from-the-launch-complex-hud), with the map, kitten selection, site controls and vantage windows.

* 2026-12-17 — The [whole-complex export audit](complex/art.md#whole-complex-export-audit) covers internal caps, rock index order, existing mesh reuse and texture compression.

* 2026-12-17 — The [complex design](complex/design.md#mission-control) and [art guide](complex/art.md) cover the larger dome panes and Mission Control's pad-facing observation bay.

* 2026-12-17 — The [rover parts guide](../../ooo-rovers/docs/rovers/parts.md#building-a-rover-in-the-editor) and [test guide](game-tests.md#in-the-editor) cover assembly from an empty editor, stock structural parts and proving-grounds drives.

* 2026-12-17 — Added [inspection cameras](../../ooo-rovers-core/docs/rovers/integration.md#inspection-cameras) and their [game tests](game-tests.md#rover-controls-and-hud).

* 2026-12-17 — The [facility signs](complex/design.md#facility-signs), [art guide](complex/art.md) and [test guide](game-tests.md) cover the PSSPS seal, site lettering and matched game views.

* 2026-12-17 — The [rover controls](../../ooo-rovers-core/docs/rovers/integration.md#keys-while-a-rover-is-controlled-switched-on-controllable-and-the-map-is-not-open) and [test guide](game-tests.md#rover-controls-and-hud) record the input capture fix, faster speed commands and compact HUD.

* 2026-12-17 — The [art guide](complex/art.md), [render diagnostics](complex/render-diagnostics.md), and [test guide](game-tests.md#launch-complex-hotspot-survey) document the launch complex hotspot survey, targeted geometry and texture changes, and held-view comparisons.

* 2026-12-17 — The [rover integration guide](../../ooo-rovers-core/docs/rovers/integration.md#native-physics-recovery) records the collider transform race and recovery safeguards. The [test guide](game-tests.md#proving-grounds-stress-drives) adds repeatable single-rover and shared-physics drives.

* 2026-12-16 — The [complex design](complex/design.md) records the proving grounds terrain, embedded rocks and Parkes controls. The [rover integration guide](../../ooo-rovers-core/docs/rovers/integration.md) records the reset grid and shared physics pause.

* 2026-12-16 — The [rover integration](../../ooo-rovers-core/docs/rovers/integration.md#rover-physics-tuning) and [physics](../../ooo-rovers-core/docs/rovers/physics.md#live-terrain-tuning) guides record the live terrain tuning window and its effect on the solver.

* 2026-12-16 — The [rover integration guide](../../ooo-rovers-core/docs/rovers/integration.md) documents the HUD Reset, shared physics pause and cached-impulse check. The [rover issues](../../ooo-rovers-core/docs/rovers/known-issues.md) record the Proving Grounds access violation.

* 2026-12-16 — The [rover integration guide](../../ooo-rovers-core/docs/rovers/integration.md#native-physics-recovery) documents the native NaN recovery prototype and the [test guide](../../ooo-rovers-core/docs/game-tests.md#native-rover-recovery) lists the fault-injection cases.

* 2026-12-16 — The launch complex [design](complex/design.md) and [integration guide](complex/integration.md) document the proving grounds launch location. The [test guide](game-tests.md) covers an editor launch with the crawler occupied.

* 2026-12-16 — The [launch complex art guide](complex/art.md) records the McDEANS plaza stand and its stock sardine packs. The [test guide](game-tests.md) lists the day and night views.
* 2026-12-16 — [Render Diagnostics](complex/render-diagnostics.md) documents the live HUD, held camera, and layer comparisons. [Quick Vessel Switch](quick-vessel-switch.md) documents clicking a vessel name to follow it.
* 2026-12-16 — The [launch complex integration guide](complex/integration.md#drawing) records per-cascade shadow bounds and measurements. The [test guide](game-tests.md#per-cascade-shadow-culling) covers the paired site-wide and per-cascade sweep.
* 2026-12-16 — The launch complex [art](complex/art.md) and [integration](complex/integration.md#drawing) guides cover reused meshes, texture targets and Blender authoring. The [test guide](game-tests.md) records the matching KSA views and native GPU measurements.
* 2026-12-16 — [Quick Vessel Switch](quick-vessel-switch.md) documents the vessel shortlist, stock keyboard routing and the in-game scenario.
* 2026-12-16 — The launch complex feature set and test guide cover the floating VAB editor, deck clearance after live edits, Mission Control lighting and art fixes, and the three lifted golf carts. The rover feature set adds the clickable brake and half-second pause at zero.
* 2026-12-16 — The rover physics guide now records the parked sinkage and pressure-continuity regressions and the contact verification results. The game guide documents wheel-footprint marks and body-fixed course telemetry.
* 2026-12-16 — The [test guide](game-tests.md) now includes the Release and headless commands, the isolated KSA setup, and the local validation record. The overview lists implemented features and open work for each system.
* 2026-12-16: known issues: `known-issues.md` (the lists, how to keep them, limits of the game), `rovers/known-issues.md` and `complex/known-issues.md`; the index now goes from what the mod is and must do, over what is open, to how it works; both plans are marked as history and their open points moved to the known issues.
* 2026-12-16: smaller textures: the PNG masters move to `art/textures`, `art/complex/basis.py` writes the shipped `.ktx2` files (art page, "Texture compression"), `check-stage.py` refuses stale ones; launch complex art page gains "Texture budget" and "Triangles".
* 2026-12-16: rover seats (D15): parts.md gains "Seats" (Rover Seat, Rover Bucket Seat, in Wing Walker's External Seat axes, the one exception to the part axes) and the ready-made crewed rovers carry them; art.md gains "Seats" (seats.py, the weave as texture); game-tests.md: the seat craft move into tests/game/vehicles and need no other mod.
* 2026-12-16: open seats (D15): `PreGameSeat` element in the part guide and the part data line, "Open seats" on the integration page (the shared `shared/ExternalCrew` drawing, own Harmony id, failure apart from the systems); the window no longer names Wing Walker for missing parts; game tests gain `rover.seats`, the sample seats and the `open-seats` scenario.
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
* 2026-12-16: rovers/integration.md Parking (why the game takes 3 to 4.3 s to put a rover on rails, file and line), Keys (a carried rover leaves the craft its keys; seated kittens weigh 50 kg), Power (out of power), Window (ready-made, steering mode, aids, range, tipping, forward arrow), Saving (steering mode, aids, joints); game-tests.md: Batch C and Task 11 scenarios, `rover.findRidge`, `rover.mark`, `rover.charge`; features/rovers.md rows with their proof.
* 2026-12-16: rovers/making-parts.md added (part makers' guide); rover physics numbers moved from rover-parts.json into PreGame* elements of the part XML.
* 2026-12-16: rovers/integration.md Hooks, Parking (cruise is a kept set speed, T is the main switch; an idle rover never holds the clock), Keys (Shift lifts the traction limit), Looks (sub-part keys, no interpolation), HUD (fixed size, slip and clock lamps, place in settings); parts.md: `tieOuter` and the arms' stand-off; game-tests.md: `drive`, `rovers`, `rover.hudReset`, `boulder` on a wheel line.
* 2026-12-16: new features/rovers.md: the defined feature set, kept with every wish of the owner.
* 2026-12-16: contracts.md "The part data line" and AGENTS.md article 10: parts are data in part XML, open to asset-only mods by others.
* 2026-12-16: rovers/physics.md Drivetrain: set speed (speed law toward each wheel's spin in the turn, `SetSpeed` ramp and top) and its checks; testing.md: `setSpeed` in course files.
* 2026-12-16: rovers/physics.md Obstacles: overlapping cores take a converged EPA on a grown inner cylinder, sharpened by a lifted closest-point search, with a 20 um band and a kept way out against chatter; Checks: rocks near first overlap, cost near first overlap, warm start skips only thin plates, benchmark without target.
* 2026-12-16: integration.md: chassis contact left to the game, failed steps and switch-off, where the rig is built, the patch sized once; game-tests.md: `rover.place`, `rover.drive`, `rover.course`, `rover.trace`, `rover.dropWheel`, the `stand`, `roll` and `boulder` scenarios and the `wheels-ground` shot list.
* 2026-12-16: rovers/testing.md: the course driver holds the line, `off course` verdict, `holdLine`; rovers/physics.md: stair steps of 0.45 m and the Scout's 0.6 m stall with its reason, steering-limit check by curvature, ballistic row names `ridge-jump`.
* 2026-12-16: rovers/physics.md: motor torque bounded by power and power share both ways, ride height, support-polygon tipping reach, steering belongs to the suspension, one row per motor check and new checks (top speed, ballistic flight, kerb trip, braking against the soil, slope45); parts.md: part file format and the ranges each number must lie in; testing.md: `why` in course files, slope45, bench reports allocation.
* 2026-12-16: rovers/physics.md: "Handing the velocity back" (the host's own pose and gyroscopic step, solved for the pose it will reach) and "Failed steps" (non-finite, implausible energy, throws); grip on rocks matched by nearest place on the shape; loose shapes turn inside the step; Checks: host pose step, free flight at 0.6 to 6 rad/s, every rover on every soil driven and dropped, absurd masses and long steps, parking every rover on its home soil (not met yet by the rocker-bogies), benchmark fails only at four times its target; integration.md step 6: the report goes to the body as it is.
* 2026-12-16: rovers/physics.md Obstacles: one rule for cores within 1 mm and overlapping (least clearance over directions), thin plates pushed back the side the wheel came from, contacts kept shape by shape (8 per wheel), the obstacle benchmark fails only at four times its target; Checks: pressing through the first overlap, plates, too few places.
* 2026-12-16: rovers/physics.md: drivetrain as built (steering geometry, traction limit, downhill hold, steering limit, in the air), how the rig is built from parts, the anti-roll spring dropped, drive and course checks; parts.md: Motor S and Motor L retuned, how the ready-made rovers do on the courses; testing.md: the lab's drive, bench and sweep commands and the course files.
* 2026-12-16: rovers/art.md: "Metal in the game's light" (how the game's shader lights metal, the stock textures, the rule `surfaces.for_game` applies, targets per material, the `game` preview light), texture sizes and the 110 MB budget with the cost per set; game-tests.md: the `parts-ground` shot list on the Moon.

* 2026-12-16: rovers/physics.md implicit step: substeps cut at a first touch always add up to the host step, the rim on a rock takes the closing speed, grip held implicitly; Checks: wall of 2.5 R split into slick and full-grip faces, rocker-bogie over a rock with the Surveyor, rovers whose motors cannot lift a wheel left off the stair, throws at a rock up to 60 m/s.
* 2026-12-16: integration.md: ground grid spacing settled at 0.5 m from the probe scenario, patch up to 24 x 24, height cache per rover; game-tests.md: rover bridge commands and the probe scenario.
* 2026-12-16: rovers/physics.md mechanism, suspension, drivetrain, implicit step and state: what the rig and the implicit step do as built (armature, bump-positive coordinates, momentum carried between substeps, linearised forces reported, whole state restored on a failed step), rover checks added to Checks.
* 2026-12-16: rovers/physics.md Obstacles: exact closest points per shape feature, the per-wheel contact memory (warm start, early rejection), floor pieces merged into one floor, new checks for seams, kerbs and the warm start.
* 2026-12-16: game-tests.md: Seats (Wing Walker seats on the frames, in an instance of their own), the parts-close and seats shot lists, the pg-show-* craft; parts.md: the cores' lamp is the game's battery status light.
* 2026-12-15: parts.md: the corners' moving-mass rule written out with worked sums, icon angles; the physics file ships as RoverParts/rover-parts.json.
* 2026-12-15: parts.md: corner masses split into fixed and moving, one steering rule for corners and rocker-bogies, rocker mass centres, Node connectors on cores, batteries and the mast.
* 2026-12-15: rover parts in the game: parts.md gains the connectors the game needs for surfaces and nodes, sub-part names, derived wheel numbers and why cores cannot be the root; game tests list the test craft, the parts scenario and shot list, and how to test in the editor.
* 2026-12-15: game tests page added with the mod's first projects; overview says how the clock pace reaches the game.
* 2026-12-15: bundle created with the constitution, contracts, rover physics design, part contract, art guide and plan.
