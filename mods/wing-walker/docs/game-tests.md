---
type: Validation Guide
title: Testing Wing Walker in the game
description: The harness layer and test vehicles, the wingwalker.* bridge commands and what the smoke, riders, probe, supplies, boarding, editor, saves and cooler scenarios check, with what is still not scriptable.
tags: [testing, harness, scenarios, ksa-agent, validation, wing-walker]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-11T15:30:00Z }
status: stable
---

# Harness layer

`ksa-agent.json` deploys the mod and the test vehicles in `tests/game/vehicles/`, and turns on
`graphics.vesselCubemapReflections`. The `probe` scenario needs that setting, and the game only creates the probe
viewports if it is on at startup (`Program.IsVesselReflectionProbeActive`). The harness base config sets it back to
off on every launch for the other mods.

```
harness/ksa-agent --mod wing-walker launch --build
harness/ksa-agent --mod wing-walker run riders        # or any scenario below; --check validates offline
```

The designs carry **no crew**. Removing a vessel with named crew, as `vehicle.spawn replace` and `clearSite` do,
kills them, so named kittens would pile up as KIA across runs. Each scenario therefore:

1. releases the bridge's mouse button (`ui.pointer down=false`; a failed run can leave it held), then runs
   `wingwalker.assign all=true`, which empties every Wing Walker seat (a failed earlier run leaves crew);
2. seats roster kittens with `wingwalker.assign kitten=auto`;
3. ends by emptying the seats again.

| Design | Parts |
| --- | --- |
| `ww-seated` | One External Seat (chair, headrest, runners, base, door). |
| `ww-standing` | One Standing Mount (foot straps, door). |
| `ww-pair` | Two External Seats on one vessel; the second hangs off the first by a surface connection 1.2 m to the side. This is the case KSA 6023's exact-seat boarding fixed. |
| `ww-cooler` | One External Seat with a Red and a Stainless Steel Beverage Cooler on its sides, 0.8 m out. The file holds no supplies or lid state, so both spawn full and closed. |

# Bridge commands

`src/Game/AgentCommands.cs`, compiled in through `harness/sdk/AgentHooks.props`; nothing extra ships.

Seats are numbered per vessel in the order of the tree's `IVASeat` modules, counting only Wing Walker mounts. In
the editor they are numbered across its part trees, the craft first, then the loose groups. Each action calls what
the player's own control calls.

| Command | Params | Result |
| --- | --- | --- |
| `wingwalker.state` | `reset`, `vehicle` | The state of the mod, the vessels and the editor, in these groups. |
| | | **Mod:** `applied` and `lastError` (the patch set), `partsLoaded` (seated, standing, cooler: both finishes). |
| | | **Parts:** `parts.seated` / `standing` / `cooler` / `coolerSteel`: `editorTags`, `subParts`, `thumbnailRotation` and `thumbnailMeshes` (what the editor's part icon draws, from the game's own `ThumbnailCreator.AddPart`); `editorCategory` (`name`, `listed` in the editor's category column, `all`). |
| | | **Window:** `window.visible`, `signature` (`MSC-WWK`), `drawnFrames` (frames the console shell was drawn since `wingwalker.window` showed it). |
| | | **Counters:** `stats` (see below). |
| | | **Probe:** `active`, `followed` and `controlled` vessel. |
| | | **Vessels:** `vehicles` (every vessel with a mount): `controlled`, `followed`, `authority`, and `receivesProbeNow` (`Program.ReceivesVesselReflectionProbe` for the main view). |
| | | **Seats** (in each vessel's `seats`): `index`, `instanceId`, `part`, `standing`, `kitten`, `assigned`, `renderable`, `receivesProbe` (the flag last drawn), `hideHead`, `modelDrop` (eye to model origin: 0 seated, 0.7552 standing), `door`, `meals`, `canisters`, `fullMeals`, `fullCanisters`, `maxMeals`. |
| | | **Totals:** `riders`, and `evaKittens` (id, controlled, nearest `boardTarget` and `boardSeat`). |
| | | **Editor:** `editorOpen`, and `editor` when it is open (the editor's mounts). |
| `wingwalker.cooler` | `vehicle`, `lid` | `templates` (both finishes: `maxMeals`, `passesSurfaceAttachments`) and `live`, every cooler on a vessel: `vehicle`, `part`, `meals`, `canisters`, `maxMeals`, `fullLoadMeals`, `fullLoadCanisters`, `lid` (`time`, `goal` in seconds, `state`, and `degrees`: how far `Lid`, `LidCollider`, `LidTrim` and `LidFoil` are really turned). `lid` (0 to 1) first sets the lid's goal, as the part's Actuate slider does; the lid then moves by itself. |
| `wingwalker.window` | `visible` | Shows (default) or hides the info window, as its Mods menu item does; showing zeroes `drawnFrames`. Returns `wingwalker.state`. The window is drawn only while the interface is shown (`ui.set visible=true`). |
| `wingwalker.assign` | `vehicle`, `seat`, `kitten`, `all` | Seats a roster kitten (`auto`: the first one alive, not retired and in no vessel) or empties the seat (`""`) through `Vehicle.SetSeatCrew`, as the part's Crew controls do; in the editor it works on the editor's mounts. `all` empties every mount of every vessel. Returns `kitten`, `result` (`CrewSeatResult`) and the state. |
| `wingwalker.eva` | `vehicle`, `seat` | The crew portrait's EVA button: `EVADoor.PerformEvaForSeat`. The kitten appears, controlled, on the next frame. Returns `kitten` and `request` (`Queued`, `EmptySeat`, `NotOnRoster`, `NoDoor`). |
| `wingwalker.board` | `kitten`, `vehicle`, `seat`, `approach`, `nearest`, `board` | `nearest` (the default without `vehicle`) is the board key: `KittenEva.FindBoardTarget`, then `BoardVehicle`. With `vehicle` and `seat` and no `nearest`, the door aligned with that seat, boarded only if `CheckBoarding` is `Ready`, as the board prompt does. `approach` (0 to 3 m) first moves the kitten that far outside the chosen door, along the direction the game pushes it out, and builds the orbit the way `EVADoor`'s own spawn does (`Orbit.CreateFromStateCci`, `Teleport`). This is test setup standing in for the jetpack flight back: the game puts an EVA kitten out of its 1 m boarding range. The move shows on the next frame, so pass `board=false` and board in a later call. Returns `check`, `target`, `targetSeat`, `result` and the state. |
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

`tests/game/scenarios/`. Last full pass: 2026-12-24 against KSA 2026.12.16.6121 (harness, agent-bridge and wing-walker only), all
eight in sequence with no failure. The steps and times in the table are from the pass of 2026-12-11 on KSA 6067; the steps are the same.

| File | What it checks | Steps, time |
| --- | --- | --- |
| `smoke.json` | The shared smoke steps (in flight, every deployed mod loaded, a picture), plus: all six patches installed with KSA 6067's signatures, no error, both part templates loaded, the vessel probe active; every part tagged only `Wing Walker` and that category listed, the part icons drawing the chair cloth and frame (and the straps) with the upright turn; the info window shown in the console style (a picture) and hidden again. | 46, 1.7 s |
| `riders.json` | `ww-seated` on the pad and `ww-standing` on open ground 17 m east, a roster kitten each. The standing body started the ground idle. Over 2 s the non-controlled rider is drawn by the mod (`flightSeatSubmits`), both riders are helmeted, the standing rider plays the ground idle, also paused. Model drop: 0.74 to 0.77 m standing, under 0.01 m seated. In IVA from each seat, `hideHead` is true. Pictures: each mount controlled and not controlled, paused, and the IVA views (the mounts stand on the pad lying back, so IVA looks at the sky). | 82, 16 s |
| `probe.json` | KSA 6016. Following the non-controlled seat: its rider gets the probe flag and is drawn with it (`probeSeatSubmits`), the controlled standing rider does not, and the probe faces skip the followed vessel (`probeFaceSkips`). Following the standing mount: the flags swap. Pictures of both, and of the cubemap debug window (sky and ground only). | 57, 9 s |
| `supplies.json` | KSA 5991. A fresh seat has `maxMeals`, meals and full load all 4, and 1 canister (full load 1). A rider-only craft has `Full` authority, also with Require Signal on; with the seat emptied the craft has `None`. | 38, 4 s |
| `boarding.json` | KSA 6023, on `ww-pair` in a 200 km orbit (it loads as written: two seats, two doors). The second seat's kitten goes out on EVA (`Queued`) and appears out of boarding range (no target). After `approach` 0.5 m at the second door, its nearest target is seat 1 and the board key puts it back in seat 1 while seat 0 stays empty. A second EVA, another kitten in seat 1, then boarding through that door: `SeatTaken`, nothing boards. With seat 1 freed, the board key seats it in seat 1 again. | 68, 6 s |
| `editor.json` | `ww-seated` loaded in the editor with a kitten. The editor rider is drawn (`editorSeatSubmits`). A select click with the move tool releases the kitten and Undo brings it back. A pick-up click with every tool off releases it and a second click puts the mount down. An Alt-click copy releases it, leaving both the original and the copy empty. No pictures: the game takes none in the editor. | 54, 3 s |
| `saves.json` | A kitten on each mount, `game.save` (`wing-walker-test`), both seats emptied, `game.load`. Each seat has its own kitten back, the mount still stands, the seat still has 4 meals, and both riders are drawn. The save stays in the instance (the bridge has no delete), and the next run overwrites it. | 37, 5 s |
| `cooler.json` | KSA 5991 and the lid, on `ww-cooler`. Both finishes' templates have `maxMeals` 12 and pass surface attachments. Each fresh cooler holds 12 meals and 2 canisters, its full load, with the lid closed. Goal 1 opens both lids (1.2 s, `Deployed`). With the lids half open, `game.save` (`wing-walker-cooler-test`), lids shut, `game.load`: the lids are half open again and the stores full. Every lid piece is turned the same each time (0, 100, 50 degrees). Pictures: closed and open, where the lid and body match in finish and the foil lining has no holes. | 92, 14 s |

Expectations changed by the first live run:

* The standing-pose restart happens on the first draw, before the counters are reset, so it is checked before the reset.
* An empty seat's craft has `None` authority.
* An EVA kitten from a Wing Walker door starts out of boarding range. The game puts it the kitten's bounding radius
  plus 0.25 m out from the door, beyond `KittenEva`'s 1 m, so the boarding scenario uses `approach`.
* The seat IVA check now takes control of the seat's vessel first. `camera.mode IVA` enters the controlled vessel.

## Not scriptable

* **Pictures:** what a rider looks like (lighting, smear, helmet ears) is judged only by reading the pictures. The
  probe's visual effect on the rider is not compared. The editor cannot be photographed with `shot`.
* **Boarding cases:** the `AlreadyAboard` and `NoFreeSeat` refusals have no scenario. Flying the kitten back to the
  door is replaced by `approach`.
* **Editor:** the gizmo-drag release (grab the gizmo, drag) needs a real pointer over the gizmo, and the symmetry
  copy needs symmetry placement. Only the click, select and Alt-copy paths are driven, and the `PartCloner.Gather`
  prefix that the symmetry copy shares is covered through Alt-copy.
* **Cooler:** picking a finish in the editor, taking supplies on EVA, crew access through a habitat passage, unequal or
  partly used stores ([plan](plans/BEVERAGE_COOLER.md)).
* **Portrait:** the standing portrait height is not checked.
