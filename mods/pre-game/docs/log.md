---
type: Log
title: pre-game docs log
description: Structural changes to this bundle, newest first.
---

# Log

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
