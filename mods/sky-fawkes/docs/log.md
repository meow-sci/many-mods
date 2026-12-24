# Update log

## 2026-12-24 (KSA 2026.12.16.6121)
* **Update**: DESIGN.md: 5.1 "Its shape" (the voxel grid's empty margin, a part without a mesh taken from its colliders, so
  a kitten on EVA has gas), 9.1 the run on 6121. overview.md points to the upgrade map's history for the last upgrade.

## 2026-12-14 (streamers of long craft stay behind them)
* **Update**: DESIGN.md: 2.1 "One flame that splits" and "The streamers of a long craft stay behind it", the distance in
  "A strand has no place where it begins", 9.1 what it costs.

## 2026-12-14 (no streaks from ahead)
* **Update**: DESIGN.md: 2.1 "From ahead the gas has no streaks". game-tests.md: new shot list `reference-ahead`, and the
  count of the scenarios.

## 2026-12-14 (plasma clings to craft that tumble)
* **Update**: DESIGN.md: 5.1 "A craft that turns" (the pace of the gas, its box, the gas turned with the hull), 5.2 the
  airflow smoothed in inertial axes, 2.3 `GasTurn.comp`, 9.1 its cost. game-tests.md: new `tumbling-debris` and the shot
  list `reference-tumble`.

## 2026-12-13 (soft glow at a quarter up close)
* **Update**: DESIGN.md: 6 (both soft layers of a craft the camera is close to go to a quarter-resolution target), 2.1,
  2.2 and the settings table (Fine Glow) follow, 9.1 what it saves and what differs. game-tests.md: new `soft-glow`.

## 2026-12-13 (GPU time with vsync off)
* **Update**: game-tests.md: GPU rows are read with vsync off, the flow held and the reload waited out. DESIGN.md: 9.1
  what the three reference craft cost by view, read that way, and where the time goes. 9.1 also: what the soft layers at a
  quarter of the resolution would save, and why they stay at half.

## 2026-12-13 (reference pictures)
* **Update**: game-tests.md: "Shot lists", the reference pictures of the capsule, the robot and the station that two
  builds are compared with.

## 2026-12-13 (streamer starts, cheaper far glow)
* **Update**: DESIGN.md: 2.1 "A strand has no place where it begins" (replaces the open point about bright strand
  starts; a forming strand has its light only where the gas is), "A strand is never a beam" (a strand close to the camera spreads out with the same light, in a half-resolution
  layer of its own) and "From ahead the heat shield has no rim" (streamers left out by their roots, the gas beside the
  hull held as the face is); 2.2 the half-size and quarter-size copies of the field a far craft is drawn
  from, and what is aliasing at 40 radii; 5.1's memory, 6's march, 9.1's costs. game-tests.md: `distance-look` expects
  the copies by distance.

## 2026-12-13 (the same look near and far)
* **Update**: DESIGN.md: 2.2 "Near and far" (one box, the same streamers and sparks and one way of drawing at every
  distance; the march steps by the pixel where the cells are finer; the far boost keeps the hue and begins where a
  craft is a few pixels), 2.1 (the plume from the craft's edge on, the heat shield seen from ahead, slim sparks), 5.1
  "Its size", 5.3 and 6 follow, 9.1's costs by distance. game-tests.md: new `distance-look` with `check_distance.py`,
  `flythrough.py`, `skyfawkes.animate phase`, how to read GPU time of a small pass; `distance` expects one box.

## 2026-12-13 (round streamers)
* **Update**: DESIGN.md: "Streamers and sparks are round, not flat", the plume in the half-resolution target, view
  bindings kept by the depth image's generation, costs. game-tests.md: new `end-on-views` with `check_edges.py` and the
  design `booster-cluster`.

## 2026-12-12 (plume, streamer variation)
* **Update**: DESIGN.md: "No two sides alike", "A plume with bright strands in it", "Streamers start by the craft's
  thickness", the Variation and Plume Glow settings and the costs; game-tests.md: counts of `advanced-look`
  and `settings-fields`.

## 2026-12-12 (steady craft size)
* **Update**: DESIGN.md 5.1 "Its shape": a craft keeps its measured box while it changes voxels. game-tests.md: new
  `steady-shape`; `trail-length` launches its own capsule.

## 2026-12-12 (far-away glare)
* **Update**: DESIGN.md 2.2: where the glare of a craft far away sits and why its peak is held down.

## 2026-12-12 (fewer, thicker streamers)
* **Update**: DESIGN.md: streamers are few, wide where they leave the craft and narrow on their way back; three settings (amount, width, taper); 5.1's numbers, 9.1's costs. game-tests.md: `advanced-look` covers the three settings, `settings-fields` scrolls the LOOK tab, which no longer fits a 1080-pixel window.

## 2026-12-12 (kittens outside)
* **Update**: DESIGN.md: kittens on a craft's seats are part of its shape (`CrewShapes`), streamers keep within 45 degrees of the flow off small things and fade when seen on their end; 9.1 and 9.2 follow. game-tests.md gains `wing-walker-seats` (the one scenario that needs another mod) and its design `capsule-riders`; `planet-colours` covers Ganymede.

## 2026-12-12 (streamers along the flow)
* **Update**: DESIGN.md: streamers leave the craft where the gas does and follow the solved flow (`GasStreams.comp`). game-tests.md gains `planet-colours`; `hook-cost` launches its own craft.

## 2026-12-12 (GPU renderer)
* **Update**: DESIGN.md is rewritten for the volumetric GPU renderer, which replaced the mesh renderer: the gas solver and its boxes, distance and opacity settings, the five settings tabs. Its records of runs of the old renderer are gone (git has them); 9.1 starts anew. overview.md, game-tests.md (scenarios `distance`, `break-up` and `second-view`, twenty now; `skyfawkes.gas`) and experiments/gpu-volumetric.md (now historical) follow.

## 2026-12-12
* **Add**: experiments/gpu-volumetric.md, the write-up of the GPU-only plasma spike (`skyfawkes.gpu`, off by default), with its pictures in experiments/gpu-volumetric/. It also records that colliders of unevenly scaled parts put today's plasma on discs the craft does not have.

## 2026-12-11 (console style)
* **Update**: DESIGN.md 5.4 describes the settings window in the game's console style (MSC-SFX; EFFECT, LOOK, PREVIEW and DIAGNOSTICS tabs, fitted to each tab's height; `skyfawkes.settings tab`, `skyfawkes.state settingsUi`), and 9.1 records its in-game run. game-tests.md gains the `settings-window` scenario (seventeen now) and describes `settings-fields` clicking the recorded control points; overview.md says console style.

## 2026-12-11 (shared Mods menu)
* **Update**: Mods > Sky Fawkes is now drawn by the shared `ModsMenu` module (`shared/ModsMenu/`) instead of the mod's own `MenuHooks`/`DrawMenu`; same menu, same `skyfawkes.state` menu fields (read from `ModsMenu.Installed`/`LastFrameBarShown`/`LastFrameOpen`). DESIGN.md 5.4 says so; the `mods-menu` scenario is unchanged (not yet re-run live).

## 2026-12-11
* **Update**: ksa-6067-compatibility.md records the in-game run on 6067 ("In game on 6067"), DESIGN.md 9.1 has the 6067 entry and 9.2 keeps only what was not seen in game; game-tests.md notes that `mods-menu` moves the game window for its auto-hide part.
* **Add**: ksa-6067-compatibility.md, the review of the KSA 2026.11.25.5949 to 2026.12.7.6067 upgrade. The game touchpoints now live in the repository's upgrade corpus, docs/upgrade-ksa/mods/sky-fawkes.md, which AGENTS.md and overview.md point to. DESIGN.md names 6067 as its target and lists the 6067 in-game checks as open (9.2).

## 2026-12-06
* **Create**: Bundle created during the move into many-mods: existing documents got frontmatter; overview.md was added; game-tests.md was added from the testing rules of the old AGENTS.md and sky-fawkes's scenario table from the old harness/docs/HARNESS.md.
