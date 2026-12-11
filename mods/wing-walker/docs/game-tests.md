---
type: Validation Guide
title: Testing Wing Walker in the game
description: The harness layer and test vehicles, the wingwalker.* bridge commands and what the smoke, riders, probe, supplies, boarding, editor and saves scenarios check, with what is still not scriptable.
tags: [testing, harness, scenarios, ksa-agent, validation, wing-walker]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: draft
---

# Harness layer

`ksa-agent.json` deploys the mod and the test vehicles in `tests/game/vehicles/`, and turns on
`graphics.vesselCubemapReflections`. The `probe` scenario needs that setting, and the game only creates the probe
viewports if it is on at startup (`Program.IsVesselReflectionProbeActive`). Once written, the key stays in the
instance's `settings.toml` after a later run with another mod, because the layer only adds settings for this mod.

```
harness/ksa-agent --mod wing-walker launch --build
harness/ksa-agent --mod wing-walker run riders        # or any scenario below; --check validates offline
```

The designs carry **no crew**. Removing a vessel with named crew, as `vehicle.spawn replace` and `clearSite` do,
kills them, so named kittens would pile up as KIA across runs. Each scenario therefore:

1. starts with `wingwalker.assign all=true`, which empties every Wing Walker seat (a failed earlier run leaves crew);
2. seats roster kittens with `wingwalker.assign kitten=auto`;
3. ends by emptying the seats again.

| Design | Parts |
| --- | --- |
| `ww-seated` | One External Seat (chair, headrest, runners, base, door). |
| `ww-standing` | One Standing Mount (foot straps, door). |
| `ww-pair` | Two External Seats on one vessel; the second hangs off the first by a surface connection 1.2 m to the side. This is the case KSA 6023's exact-seat boarding fixed. |

# Bridge commands

`src/Game/AgentCommands.cs`, compiled in through `harness/sdk/AgentHooks.props`; nothing extra ships.

Seats are numbered per vessel in the order of the tree's `IVASeat` modules, counting only Wing Walker mounts. In
the editor they are numbered across its part trees, the craft first, then the loose groups. Each action calls what
the player's own control calls.

| Command | Params | Result |
| --- | --- | --- |
| `wingwalker.state` | `reset`, `vehicle` | The state of the mod, the vessels and the editor, in these groups. |
| | | **Mod:** `applied` and `lastError` (the patch set), `partsLoaded` (seated, standing). |
| | | **Counters:** `stats` (see below). |
| | | **Probe:** `active`, `followed` and `controlled` vessel. |
| | | **Vessels:** `vehicles` (every vessel with a mount): `controlled`, `followed`, `authority`, and `receivesProbeNow` (`Program.ReceivesVesselReflectionProbe` for the main view). |
| | | **Seats** (in each vessel's `seats`): `index`, `instanceId`, `part`, `standing`, `kitten`, `assigned`, `renderable`, `receivesProbe` (the flag last drawn), `hideHead`, `modelDrop` (eye to model origin: 0 seated, 0.7552 standing), `door`, `meals`, `canisters`, `fullMeals`, `fullCanisters`, `maxMeals`. |
| | | **Totals:** `riders`, and `evaKittens` (id, controlled, nearest `boardTarget` and `boardSeat`). |
| | | **Editor:** `editorOpen`, and `editor` when it is open (the editor's mounts). |
| `wingwalker.assign` | `vehicle`, `seat`, `kitten`, `all` | Seats a roster kitten (`auto`: the first one alive, not retired and in no vessel) or empties the seat (`""`) through `Vehicle.SetSeatCrew`, as the part's Crew controls do; in the editor it works on the editor's mounts. `all` empties every mount of every vessel. Returns `kitten`, `result` (`CrewSeatResult`) and the state. |
| `wingwalker.eva` | `vehicle`, `seat` | The crew portrait's EVA button: `EVADoor.PerformEvaForSeat`. The kitten appears, controlled, on the next frame. Returns `kitten` and `request` (`Queued`, `EmptySeat`, `NotOnRoster`, `NoDoor`). |
| `wingwalker.board` | `kitten`, `vehicle`, `seat` | Without `vehicle`, the board key: `KittenEva.FindBoardTarget`, then `BoardVehicle`. With `vehicle` and `seat`, the door aligned with that seat, boarded only if `CheckBoarding` is `Ready`, as the board prompt does. Returns `check`, `target`, `targetSeat`, `result` and the state. |
| `wingwalker.editor` | `action`, `seat`, `gizmo` | A left-button release in `VehicleEditor.OnMouseButton` with the mount as the highlighted part. `click` picks it up or puts it down, or selects it when a tool is on; `copy` is the Alt-click duplicate. `gizmo` first turns the move tool on (true) or every tool off (false). Returns `handled`, the editor's mounts `before` and `after`, and `stats`. |

`stats` counts, until `reset`, what the patches did (`lib/WingWalkerStats.cs`):

* **Draws:**
  * `flightSeatSubmits`: mounts on non-controlled vessels drawn by the ClearBuckets postfix;
  * `probeSeatSubmits`: of those, drawn with the probe flag;
  * `probeFaceSkips`: vessels left out of a probe capture face;
  * `editorSeatSubmits`: mounts drawn in the editor's part trees.
* **Appearance:**
  * `externalAppearances`: helmeted rider draws on any vessel;
  * `standingAppearances`: draws with the ground idle;
  * `standingPoseStarts`: zero-blend restarts of the ground idle.
* **Editor:** `editorCrewReleased`, seats emptied by an editor select, pick-up, gizmo grab or copy.

The harness cursor cannot hover world objects, and the bridge cannot build a `Ray`. The commands therefore stand in
for those two: they set what the hover would have set (the highlighted part) or call what the key calls. The game
code after that point is the player's own.

# Scenarios

`tests/game/scenarios/`. All of them pass `--check`; none has been run in the game yet (see *Not run* below). The
times are estimates.

| File | What it checks | Steps, time |
| --- | --- | --- |
| `smoke.json` | The shared smoke steps (in flight, every deployed mod loaded, a picture), plus: all six patches installed with KSA 6067's signatures, no error, both part templates loaded. | 18, ~2 s |
| `riders.json` | `ww-seated` and `ww-standing` on the pad with a roster kitten each. The non-controlled rider is drawn by the mod. Every rider is helmeted. The standing rider takes the ground idle, also paused, with its model origin 0.74 to 0.77 m below the eye; the seated origin is at the eye. Pictures: each mount controlled and not controlled, paused, and from each seat in IVA (head hidden, optional). | 77, ~30 s |
| `probe.json` | KSA 6016. The followed vessel's rider takes the probe flag whether or not it is controlled; the other rider does not, and the flag moves with the camera. The probe faces skip the followed vessel. A picture of the cubemap debug window. | 56, ~20 s |
| `supplies.json` | KSA 5991. A fresh seat has `maxMeals` 4, four meals and one canister, which is also its full load. A rider-only craft has `Full` authority, also with Require Signal on. The authority of an empty seat is logged. | 37, ~5 s |
| `boarding.json` | KSA 6023, on `ww-pair` in a 200 km orbit. The second seat's kitten goes out on EVA; its nearest board target is the second door; boarding puts it back in the second seat while the first stays empty. A taken seat refuses (`SeatTaken`, nothing boards). | 60, ~15 s |
| `editor.json` | `ww-seated` loaded in the editor with a kitten. The editor rider is drawn. A select click releases the kitten once and Undo brings it back (optional). A pick-up click and an Alt-click copy each release the kitten, leaving both mounts empty. No pictures: the game takes none in the editor. | 53, ~10 s |
| `saves.json` | A kitten on each mount, `game.save`, both seats emptied, `game.load`. Each seat has its kitten back; the mount still stands; the seat still has four meals; both riders are drawn. | 36, ~15 s |

The expected values come from the game code and the one hand-run session of 2026-12-11. Retune them from the first
scripted run.

## Not run, and not scriptable

* **Run state:** none of the scenarios has run in the game yet. Untested points:
  * that the editor and IVA steps behave as the game code reads;
  * that the `ww-pair` surface connection loads as written;
  * that an EVA kitten in orbit is still within boarding range (1 m) half a second after it leaves.
* **Pictures:** what a rider looks like (lighting, smear, helmet ears) is only judged by reading the pictures, and the
  probe's visual effect on the rider is not compared. The editor cannot be photographed with `shot`.
* **Boarding cases:** the `AlreadyAboard` and `NoFreeSeat` refusals have no scenario.
* **Editor:** the gizmo-drag release (grab the gizmo, drag) needs a real pointer over the gizmo, and the symmetry
  copy needs symmetry placement. Only the click, select and Alt-copy paths are driven, and the `PartCloner.Gather`
  prefix that the symmetry copy shares is covered through Alt-copy.
